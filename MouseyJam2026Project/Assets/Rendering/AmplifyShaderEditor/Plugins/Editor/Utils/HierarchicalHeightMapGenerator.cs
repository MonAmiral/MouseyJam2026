// Amplify Shader Editor - Visual Shader Editing Tool
// Copyright (c) Amplify Creations, Lda <info@amplify.pt>

using System;
using System.IO;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEditor;

namespace AmplifyShaderEditor
{
	// Generates a hierarchical height map from a height map for the Parallax Occlusion Mapping node's Hierarchical
	// method: an uncompressed linear R8 Texture2D asset of the height at exact 8-bit levels, every mip the 2x2 max of
	// the level below.
	//
	// Based on "Maximum Mipmaps for Fast, Accurate, and Scalable Dynamic Height Field Rendering", Tevs et al. 2008,
	// and "Quadtree Displacement Mapping with Height Blending", Drobot 2009.
	public class HierarchicalHeightMapGenerator
	{
		private const string assetsMenuPath = "Assets/Amplify Shader Tools/Generate Hierarchical Height Map";
		private const string toolsMenuPath = "Window/Amplify Shader Editor/Generate Hierarchical Height Map";
		private const string outputSuffix = "_qdm";

		// Side of the square tiles the height map is read in, so no read outgrows a managed array or render texture.
		private const int ReadTileSize = 2048;

		[MenuItem( assetsMenuPath, false, 1105 )]
		private static void Assets_GenerateHierarchicalHeightMap()
		{
			GenerateForSelection();
		}

		[MenuItem( assetsMenuPath, true )]
		private static bool Assets_GenerateHierarchicalHeightMapValidation()
		{
			return Selection.GetFiltered<Texture2D>( SelectionMode.Assets ).Length > 0;
		}

		[MenuItem( toolsMenuPath, false, 1002 )]
		private static void Tools_GenerateHierarchicalHeightMap()
		{
			GenerateForSelection();
		}

		[MenuItem( toolsMenuPath, true )]
		private static bool Tools_GenerateHierarchicalHeightMapValidation()
		{
			return Selection.GetFiltered<Texture2D>( SelectionMode.Assets ).Length > 0;
		}

		private static void GenerateForSelection()
		{
			Texture2D[] heightMaps = Selection.GetFiltered<Texture2D>( SelectionMode.Assets );
			for ( int i = 0; i < heightMaps.Length; i++ )
			{
				Generate( heightMaps[ i ] );
			}
		}

		// Channel of a height map holding the height, 0 to 3 for red to alpha: blue, or the only channel of a single
		// channel texture.
		internal static int HeightChannel( Texture2D heightMap )
		{
			int channel = 2;
			if ( GraphicsFormatUtility.GetComponentCount( heightMap.graphicsFormat ) == 1 )
			{
				channel = GraphicsFormatUtility.IsAlphaOnlyFormat( heightMap.graphicsFormat ) ? 3 : 0;
			}
			return channel;
		}

		// Generates a hierarchical height map from the height channel ( see HeightChannel ) of a square power of two
		// height map asset and saves it as "<name>_qdm.asset" next to the source. Returns its asset path, or null when
		// the height map cannot be used.
		public static string Generate( Texture2D heightMap )
		{
			if ( heightMap == null )
			{
				return null;
			}

			string sourcePath = AssetDatabase.GetAssetPath( heightMap );
			if ( string.IsNullOrEmpty( sourcePath ) )
			{
				Debug.LogError( "[HierarchicalHeightMapGenerator] The height map must be a texture asset in the project." );
				return null;
			}

			int size = heightMap.width;
			if ( heightMap.height != size || !Mathf.IsPowerOfTwo( size ) )
			{
				Debug.LogError( string.Format( "[HierarchicalHeightMapGenerator] \"{0}\" must be square and a power of two, it is {1}x{2}.", sourcePath, heightMap.width, heightMap.height ) );
				return null;
			}

			float startTime = Time.realtimeSinceStartup;
			// @diogo: GetPixels returns sRGB data undecoded; the Blit decodes it as the other techniques' sampling does,
			// and only in a linear color space project, as they do
			byte[] levels = ReadLevels( heightMap, size, !heightMap.isReadable || heightMap.isDataSRGB );

			Texture2D texture = new Texture2D( size, size, TextureFormat.R8, true, true );
			texture.wrapMode = TextureWrapMode.Repeat;
			texture.filterMode = FilterMode.Bilinear;
			texture.anisoLevel = 0;
#if UNITY_2022_2_OR_NEWER
			// @diogo: a quality level's texture mipmap limit would drop mip 0, which the march reads by texel size
			texture.ignoreMipmapLimit = true;
#endif

			int levelSize = size;
			texture.SetPixelData( levels, 0 );
			for ( int mip = 1; mip < texture.mipmapCount; mip++ )
			{
				levels = MaxReduce( levels, levelSize );
				levelSize >>= 1;
				texture.SetPixelData( levels, mip );
			}
			texture.Apply( false );

			string path = string.Format( "{0}/{1}{2}.asset", Path.GetDirectoryName( sourcePath ), Path.GetFileNameWithoutExtension( sourcePath ), outputSuffix ).Replace( '\\', '/' );
			texture.name = Path.GetFileNameWithoutExtension( path );
			if ( AssetDatabase.LoadMainAssetAtPath( path ) is Texture2D existing )
			{
				// @diogo: refill in place so materials keep their reference
				EditorUtility.CopySerialized( texture, existing );
				UnityEngine.Object.DestroyImmediate( texture );
				AssetDatabase.SaveAssets();
			}
			else
			{
				AssetDatabase.CreateAsset( texture, path );
			}

			Debug.Log( string.Format( "[HierarchicalHeightMapGenerator] Generating \"{0}\" ({1}x{1}) took {2:0.00} seconds", path, size, Time.realtimeSinceStartup - startTime ) );
			return path;
		}

		// Nearest 8-bit level 0..255 of a height, so an 8-bit source keeps its exact levels.
		internal static byte HeightLevel( float height )
		{
			return ( byte )Mathf.Clamp( ( float )Math.Floor( ( double )height * 255.0 + 0.5 ), 0.0f, 255.0f );
		}

		// The next mip of a square childSize x childSize level of 8-bit heights, each texel the max of the 2x2 below it.
		internal static byte[] MaxReduce( byte[] child, int childSize )
		{
			int mipSize = childSize >> 1;
			byte[] mip = new byte[ mipSize * mipSize ];
			for ( int y = 0; y < mipSize; y++ )
			{
				int row0 = ( 2 * y ) * childSize;
				int row1 = row0 + childSize;
				for ( int x = 0; x < mipSize; x++ )
				{
					int c = 2 * x;
					mip[ y * mipSize + x ] = Math.Max( Math.Max( child[ row0 + c ], child[ row0 + c + 1 ] ), Math.Max( child[ row1 + c ], child[ row1 + c + 1 ] ) );
				}
			}
			return mip;
		}

		// 8-bit levels of the height map's height channel ( see HeightChannel ) at size x size, read in tiles, through a
		// Blit that samples it as a shader does when blit is set, else by GetPixels at its own size.
		internal static byte[] ReadLevels( Texture2D heightMap, int size, bool blit )
		{
			int channel = HeightChannel( heightMap );
			int tile = Math.Min( size, ReadTileSize );
			byte[] levels = new byte[ size * size ];
			RenderTexture target = null;
			Texture2D readback = null;
			if ( blit )
			{
				target = RenderTexture.GetTemporary( tile, tile, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear );
				readback = new Texture2D( tile, tile, TextureFormat.RGBAFloat, false, true );
			}

			RenderTexture previous = RenderTexture.active;
			Vector2 scale = new Vector2( ( float )tile / size, ( float )tile / size );
			for ( int y0 = 0; y0 < size; y0 += tile )
			{
				for ( int x0 = 0; x0 < size; x0 += tile )
				{
					Color[] pixels;
					if ( readback == null )
					{
						pixels = heightMap.GetPixels( x0, y0, tile, tile, 0 );
					}
					else
					{
						// @diogo: tile and size are powers of two, so each target texel centre lands exactly on a source texel centre
						Graphics.Blit( heightMap, target, scale, new Vector2( ( float )x0 / size, ( float )y0 / size ) );
						RenderTexture.active = target;
						readback.ReadPixels( new Rect( 0, 0, tile, tile ), 0, 0, false );
						pixels = readback.GetPixels( 0 );
					}

					for ( int y = 0; y < tile; y++ )
					{
						int row = ( y0 + y ) * size + x0;
						for ( int x = 0; x < tile; x++ )
						{
							levels[ row + x ] = HeightLevel( pixels[ y * tile + x ][ channel ] );
						}
					}
				}
			}

			RenderTexture.active = previous;
			if ( target != null )
			{
				RenderTexture.ReleaseTemporary( target );
				UnityEngine.Object.DestroyImmediate( readback );
			}
			return levels;
		}
	}
}
