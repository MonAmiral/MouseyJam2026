// Amplify Shader Editor - Visual Shader Editing Tool
// Copyright (c) Amplify Creations, Lda <info@amplify.pt>

using System.IO;
using UnityEngine;
using UnityEditor;

namespace AmplifyShaderEditor
{
	// Generates a relaxed cone map from a height map for use with the Amplify "Parallax Occlusion Mapping"
	// node ( Relaxed Cone technique ). Output is an RGBA texture: RGB = height, A = cone ratio.
	//
	// Based on "Relaxed Cone Stepping for Relief Mapping", GPU Gems 3, Chapter 18.
	// https://developer.nvidia.com/gpugems/gpugems3/part-iii-rendering/chapter-18-relaxed-cone-stepping-relief-mapping
	//
	// The cone-ratio search can still reach O( n^2 ) over the texels on sparse maps, so the output is split
	// into tiles dispatched one at a time, with a buffer read-back between dispatches to keep the editor
	// responsive and the progress bar cancelable.
	public class RelaxedConeMapGenerator
	{
		private const string assetsMenuPath = "Assets/Amplify Shader Tools/Generate Relaxed Cone Map";
		private const string toolsMenuPath = "Window/Amplify Shader Editor/Generate Relaxed Cone Map";

		private const string computeGUID = "7cf5ed7b54f94f80928564a4c24998fd";
		private const int searchSteps = 256;
		private const string outputSuffix = "_rcm";
		private const string progressTitle = "Generating Relaxed Cone Map";

		[MenuItem( assetsMenuPath, false, 1104 )]
		private static void Assets_GenerateRelaxedConeMap()
		{
			GenerateForSelection();
		}

		[MenuItem( assetsMenuPath, true )]
		private static bool Assets_GenerateRelaxedConeMapValidation()
		{
			return Selection.GetFiltered<Texture2D>( SelectionMode.Assets ).Length > 0;
		}

		[MenuItem( toolsMenuPath, false, 1001 )]
		private static void Tools_GenerateRelaxedConeMap()
		{
			GenerateForSelection();
		}

		[MenuItem( toolsMenuPath, true )]
		private static bool Tools_GenerateRelaxedConeMapValidation()
		{
			return Selection.GetFiltered<Texture2D>( SelectionMode.Assets ).Length > 0;
		}

		private static int AlignDispatchSize( int dispatchSize, int threadsPerGroup )
		{
			return ( dispatchSize + ( threadsPerGroup - 1 ) ) / threadsPerGroup;
		}

		private static void GenerateForSelection()
		{
			Texture2D[] heightMaps = Selection.GetFiltered<Texture2D>( SelectionMode.Assets );
			for ( int i = 0; i < heightMaps.Length; i++ )
			{
				// @diogo: null means canceled or failed, either way the rest of the selection is not attempted
				string title = ( heightMaps.Length > 1 ) ? string.Format( "{0} ({1}/{2})", progressTitle, i + 1, heightMaps.Length ) : progressTitle;
				if ( Generate( heightMaps[ i ], string.Empty, title, null, true ) == null )
				{
					break;
				}
			}
		}

		// Generates a relaxed cone map from a height map asset and saves it as a TGA next to the source. The height
		// is read from the blue channel, or from the only channel of a single channel texture.
		// outputName is the file name without extension; when empty, the source name + "_rcm" is used.
		// Returns the asset path of the generated map, or null if it was canceled or could not be generated.
		// onProgress, when set, is called with the progress in the 0 to 1 range as the map is processed.
		// showProgressBar displays a cancelable progress bar; without it the generation cannot be canceled.
		public static string Generate( Texture2D heightMap, string outputName = "", System.Action<float> onProgress = null, bool showProgressBar = true )
		{
			return Generate( heightMap, outputName, progressTitle, onProgress, showProgressBar );
		}

		private static string Generate( Texture2D heightMap, string outputName, string title, System.Action<float> onProgress, bool showProgressBar )
		{
			if ( heightMap == null )
			{
				return null;
			}

			var compute = AssetDatabase.LoadAssetAtPath<ComputeShader>( AssetDatabase.GUIDToAssetPath( computeGUID ) );
			if ( compute == null )
			{
				Debug.LogError( "[RelaxedConeMapGenerator] Could not find the compute shader. Verify the computeGUID matches RelaxedConeMapGenerator.compute." );
				return null;
			}

			string sourcePath = AssetDatabase.GetAssetPath( heightMap );
			if ( string.IsNullOrEmpty( sourcePath ) )
			{
				Debug.LogError( "[RelaxedConeMapGenerator] The height map must be a texture asset in the project." );
				return null;
			}

			string directory = Path.GetDirectoryName( sourcePath );
			string filename = Path.GetFileNameWithoutExtension( sourcePath );
			string path = string.Format( "{0}/{1}.tga", directory, string.IsNullOrEmpty( outputName ) ? filename + outputSuffix : outputName );

			float startTime = Time.realtimeSinceStartup;

			AdjustSourceImportSettings( sourcePath, out SavedSourceImportSettings savedSourceSettings );

			// Generate the cone map in the source's color space. The compute reads the height decoded the way the
			// node does and encodes the output height in the same sRGB-ness ( both keyed off _SrcSRGB ), and the
			// cone map is imported to match ( see AdjustTargetImportSettings ). Captured before the source is
			// forced to linear, so this is the texture's original authored setting.
			int channel = HierarchicalHeightMapGenerator.HeightChannel( heightMap );

			// @diogo: alpha is never sRGB-encoded, a height read from it is linear whatever the import flag says
			bool sourceIsSRGB = savedSourceSettings.sRGB && channel != 3;

			int width = heightMap.width;
			int height = heightMap.height;

			int prepareKernel = compute.FindKernel( "CSPrepare" );
			int mainKernel = compute.FindKernel( "CSMain" );

			compute.GetKernelThreadGroupSizes( mainKernel, out uint kernelThreadGroupX, out uint kernelThreadGroupY, out uint kernelThreadGroupZ );

			int threadGroupX = AlignDispatchSize( width, ( int )kernelThreadGroupX );
			int threadGroupY = AlignDispatchSize( height, ( int )kernelThreadGroupY );

			var decodedHeightMap = new RenderTexture( width, height, 0, RenderTextureFormat.RFloat, RenderTextureReadWrite.Linear );
			decodedHeightMap.enableRandomWrite = true;
			decodedHeightMap.Create();

			var resultMap = new RenderTexture( width, height, 0, RenderTextureFormat.ARGBHalf, 0 );
			resultMap.enableRandomWrite = true;
			resultMap.Create();

			ComputeBuffer signalBuffer = new ComputeBuffer( 1, 4 );
			int[] signalData = new int[ 1 ];

			int tileSize = Mathf.Clamp( Mathf.Max( width, height ) / 4, 1, 512 );

			// @diogo: rounded up so the tiles cover the whole texture when a side is not a multiple of the
			// tile size, or is smaller than it; the compute skips the texels that fall outside
			int tileCountX = ( width + tileSize - 1 ) / tileSize;
			int tileCountY = ( height + tileSize - 1 ) / tileSize;
			float rcpTileCount = 1.0f / ( tileCountX * tileCountY );

			int tileThreadGroupX = AlignDispatchSize( tileSize, ( int )kernelThreadGroupX );
			int tileThreadGroupY = AlignDispatchSize( tileSize, ( int )kernelThreadGroupY );

			compute.SetVector( "_Size", new Vector2( width, height ) );
			compute.SetVector( "_RcpSize", new Vector2( 1.0f / width, 1.0f / height ) );
			compute.SetInt( "_SearchSteps", searchSteps );
			compute.SetFloat( "_RcpSearchSteps", 1.0f / searchSteps );
			compute.SetInt( "_TileSize", tileSize );
			compute.SetFloat( "_SrcSRGB", sourceIsSRGB ? 1.0f : 0.0f );
			Vector4 channelMask = Vector4.zero;
			channelMask[ channel ] = 1.0f;
			compute.SetVector( "_ChannelMask", channelMask );
			compute.SetVector( "_Wrap", new Vector2( heightMap.wrapModeU == TextureWrapMode.Repeat ? 1.0f : 0.0f, heightMap.wrapModeV == TextureWrapMode.Repeat ? 1.0f : 0.0f ) );

			compute.SetTexture( prepareKernel, "_HeightMap", heightMap );
			compute.SetTexture( prepareKernel, "_HeightTarget", decodedHeightMap );
			compute.Dispatch( prepareKernel, threadGroupX, threadGroupY, 1 );

			// @diogo: the tallest height bounds how far a texel has to search
			compute.SetFloat( "_MaxHeight", ReadMaxHeight( decodedHeightMap ) );
			compute.SetTexture( mainKernel, "_HeightMap", heightMap );
			compute.SetTexture( mainKernel, "_Height", decodedHeightMap );
			compute.SetTexture( mainKernel, "_TargetMap", resultMap );
			compute.SetBuffer( mainKernel, "_SignalBuffer", signalBuffer );

			bool canceled = ReportProgress( 0, title, filename, onProgress, showProgressBar );
			string result = null;

			for ( int tileY = 0, tileIndex = 0; tileY < tileCountY && !canceled; tileY++ )
			{
				for ( int tileX = 0; tileX < tileCountX && !canceled; tileX++, tileIndex++ )
				{
					compute.SetVector( "_TileOffset", new Vector2( tileX * tileSize, tileY * tileSize ) );
					compute.Dispatch( mainKernel, tileThreadGroupX, tileThreadGroupY, 1 );

					// Read the signal buffer back to force the dispatch to flush before the next tile.
					signalBuffer.GetData( signalData );

					canceled = ReportProgress( ( tileIndex + 1 ) * rcpTileCount, title, filename, onProgress, showProgressBar );
				}
			}

			if ( showProgressBar )
			{
				EditorUtility.ClearProgressBar();
			}

			if ( !canceled )
			{
				float generateTime = Time.realtimeSinceStartup - startTime;
				startTime = Time.realtimeSinceStartup;

				AssetDatabase.StartAssetEditing();
				SaveRenderTextureToFile( resultMap, path );
				AssetDatabase.StopAssetEditing();

				AssetDatabase.StartAssetEditing();
				AdjustTargetImportSettings( path, sourceIsSRGB, heightMap.wrapModeU, heightMap.wrapModeV );
				AssetDatabase.StopAssetEditing();

				// Read the persisted import setting back so the Console confirms the cone map's color space - it
				// should mirror the source ( sRGB for an sRGB height map, linear otherwise ).
				bool importedSRGB = ( ( TextureImporter )AssetImporter.GetAtPath( path ) ).sRGBTexture;

				result = path.Replace( '\\', '/' );

				float saveTime = Time.realtimeSinceStartup - startTime;
				Debug.Log( string.Format( "[RelaxedConeMapGenerator] Generating \"{0}\" ({1}x{2}, imported as {6}) took {3:0.00} seconds\nProcessing: {4:0.00} seconds\nSaving {5:0.00} seconds",
					path.Replace( '\\', '/' ), width, height, generateTime + saveTime, generateTime, saveTime, importedSRGB ? "sRGB" : "linear" ) );
			}
			else
			{
				Debug.Log( string.Format( "[RelaxedConeMapGenerator] Aborted generating \"{0}\" ({1}x{2})", path.Replace( '\\', '/' ), width, height ) );
			}

			AssetDatabase.StartAssetEditing();
			RestoreSourceImportSettings( sourcePath, savedSourceSettings );
			AssetDatabase.StopAssetEditing();

			RenderTexture.active = null;
			RenderTexture.DestroyImmediate( resultMap );
			RenderTexture.DestroyImmediate( decodedHeightMap );
			signalBuffer.Release();
			return result;
		}

		// Returns true when the user canceled through the progress bar.
		private static bool ReportProgress( float progress, string title, string filename, System.Action<float> onProgress, bool showProgressBar )
		{
			if ( onProgress != null )
			{
				onProgress( progress );
			}

			bool canceled = false;
			if ( showProgressBar )
			{
				canceled = EditorUtility.DisplayCancelableProgressBar( title, string.Format( "Processing {0}...   {1}%", filename, Mathf.RoundToInt( progress * 100 ) ), progress );
			}
			return canceled;
		}

		private static float ReadMaxHeight( RenderTexture decodedHeightMap )
		{
			RenderTexture.active = decodedHeightMap;
			Texture2D tex = new Texture2D( decodedHeightMap.width, decodedHeightMap.height, TextureFormat.RFloat, false, true );
			tex.ReadPixels( new Rect( 0, 0, decodedHeightMap.width, decodedHeightMap.height ), 0, 0 );
			RenderTexture.active = null;

			float maxHeight = 0;
			var heights = tex.GetRawTextureData<float>();
			for ( int i = 0; i < heights.Length; i++ )
			{
				maxHeight = Mathf.Max( maxHeight, heights[ i ] );
			}

			Object.DestroyImmediate( tex );
			return maxHeight;
		}

		private static void SaveRenderTextureToFile( RenderTexture rt, string path )
		{
			RenderTexture.active = rt;
			// The compute already wrote the height in the source's color space ( sRGB-encoded when the source is
			// sRGB, linear otherwise ). ReadPixels copies the RT values through unchanged in this project, so read
			// back raw into a linear texture and let the import flag ( AdjustTargetImportSettings ) decide how the
			// node decodes it on sample. Alpha ( the cone ratio ) is linear throughout and is unaffected.
			Texture2D tex = new Texture2D( rt.width, rt.height, TextureFormat.ARGB32, false, true );
			tex.ReadPixels( new Rect( 0, 0, rt.width, rt.height ), 0, 0 );
			RenderTexture.active = null;
			File.WriteAllBytes( path, tex.EncodeToTGA() );
			AssetDatabase.ImportAsset( path );
		}

		private struct SavedSourceImportSettings
		{
			public TextureImporterCompression compression;
			public bool sRGB;
#if UNITY_2022_2_OR_NEWER
			public bool ignoreMipmapLimit;
#endif
		}

		private static void AdjustSourceImportSettings( string path, out SavedSourceImportSettings savedSettings )
		{
			var importer = ( TextureImporter )AssetImporter.GetAtPath( path );

			savedSettings = new SavedSourceImportSettings();
			savedSettings.compression = importer.textureCompression;
			savedSettings.sRGB = importer.sRGBTexture;
#if UNITY_2022_2_OR_NEWER
			savedSettings.ignoreMipmapLimit = importer.ignoreMipmapLimit;
#endif

			if ( importer.textureCompression != TextureImporterCompression.Uncompressed ||
#if UNITY_2022_2_OR_NEWER
				 importer.ignoreMipmapLimit != true ||
#endif
				 importer.sRGBTexture != false )
			{
				importer.textureCompression = TextureImporterCompression.Uncompressed;
				importer.sRGBTexture = false;
#if UNITY_2022_2_OR_NEWER
				// @diogo: a quality level's texture mipmap limit would upload a lower mip than the reported size
				importer.ignoreMipmapLimit = true;
#endif
				importer.SaveAndReimport();
			}
		}

		private static void RestoreSourceImportSettings( string path, SavedSourceImportSettings savedSettings )
		{
			var importer = ( TextureImporter )AssetImporter.GetAtPath( path );

			if ( importer.textureCompression != savedSettings.compression ||
#if UNITY_2022_2_OR_NEWER
				 importer.ignoreMipmapLimit != savedSettings.ignoreMipmapLimit ||
#endif
				 importer.sRGBTexture != savedSettings.sRGB )
			{
				importer.textureCompression = savedSettings.compression;
				importer.sRGBTexture = savedSettings.sRGB;
#if UNITY_2022_2_OR_NEWER
				importer.ignoreMipmapLimit = savedSettings.ignoreMipmapLimit;
#endif
				importer.SaveAndReimport();
			}
		}

		private static void AdjustTargetImportSettings( string path, bool sRGB, TextureWrapMode wrapModeU, TextureWrapMode wrapModeV )
		{
			// @diogo: the cone ratios were searched with the source's wrap mode, the cone map has to be sampled with it too
			// Mirror the source's color space: the compute encoded the height to match, so an sRGB source yields an
			// sRGB cone map ( hardware decodes the height back on sample ) and a linear source yields a linear one.
			// AlphaSource.FromInput keeps the cone ratio in alpha, which stays linear regardless of the sRGB flag.
			var importer = ( TextureImporter )AssetImporter.GetAtPath( path );
			if ( importer.textureCompression != TextureImporterCompression.CompressedHQ ||
				 importer.sRGBTexture != sRGB ||
				 importer.wrapModeU != wrapModeU ||
				 importer.wrapModeV != wrapModeV ||
				 importer.alphaSource != TextureImporterAlphaSource.FromInput )
			{
				importer.textureCompression = TextureImporterCompression.CompressedHQ;
				importer.sRGBTexture = sRGB;
				importer.wrapModeU = wrapModeU;
				importer.wrapModeV = wrapModeV;
				importer.alphaSource = TextureImporterAlphaSource.FromInput;
				importer.SaveAndReimport();
			}
		}
	}
}
