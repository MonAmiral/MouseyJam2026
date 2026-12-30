// Amplify Shader Editor - Visual Shader Editing Tool
// Copyright (c) Amplify Creations, Lda <info@amplify.pt>

using UnityEngine;
using UnityEditor;

using System;
namespace AmplifyShaderEditor
{
	enum POMTexTypes
	{
		Texture2D,
		Texture3D,
		TextureArray
	};

	enum POMTangentBasis
	{
		Mesh,
		Terrain,
		Custom
	}

	enum POMMapping
	{
		UV,
		Stochastic,
		StochasticCustom,
		Triplanar,
		TriplanarCustom
	}

	enum POMPlanarSpace
	{
		World,
		Object
	}

	enum POMPlanarProjection
	{
		Triplanar,
		Biplanar
	}

	enum POMMethod
	{
		Layered,
		RelaxedCone,
		Hierarchical
	}

	enum POMStepCount
	{
		ScreenSpace,
		ViewAngle
	}

	[Serializable]
	[NodeAttributes( "Parallax Occlusion Mapping", "UV Coordinates", "Calculates offseted UVs for parallax occlusion mapping", tags: "pom" )]
	public sealed class ParallaxOcclusionMappingNode : ParentNode
	{
		private const string ArrayIndexStr = "Array Index";
		private const string Tex3DSliceStr = "Tex3D Slice";

		private readonly GUIContent[] m_channelOptionsContent = { new GUIContent( "Red Channel" ), new GUIContent( "Green Channel" ), new GUIContent( "Blue Channel" ), new GUIContent( "Alpha Channel" ) };
		private readonly GUIContent m_channelContent = new GUIContent( "Channel", "Texture channel read as the height map (white = raised)." );
		private readonly GUIContent m_invertContent = new GUIContent( "Invert Height", "Inverts the height Channel, reading it as depth instead of height (white = deepest)." );
		private readonly GUIContent[] m_mappingOptionsContent = { new GUIContent( "UV" ), new GUIContent( "Stochastic" ), new GUIContent( "Stochastic Custom" ), new GUIContent( "Triplanar" ), new GUIContent( "Triplanar Custom" ) };
		private readonly GUIContent m_mappingContent = new GUIContent( "Mapping", "How the height map is laid onto the surface. The Coords output gives the pattern at the displaced position, to sample the other maps with. Not available for 3D textures.\n\nUV marches along the UV input.\n\nStochastic hides the repetition of the height map by blending three shifted copies of it, at three height samples per step, and matches the Stochastic Tiling function.\n\nStochastic Custom takes UV1, UV2, UV3 and Weights, computed once per pixel, and falls back to UV while any of them is unconnected. The three UVs must only be shifted copies of UV.\n\nTriplanar projects the height map along the world or object axes and matches Triplanar Sample, which takes the projection from the Coords output. Scale is then in projection-space units, Clip Edges and Tangent Basis do not apply, Clip Silhouette only uses the X curvature, and the Coords output's Position field gives the displaced position in the projection space.\n\nTriplanar Custom takes Position, Normal and View Dir, all in one space of your choice, plus Weights when Projection is Triplanar, and falls back to Triplanar while any of them is unconnected. The custom View Dir is not swapped for the light in shadow passes." );
		private readonly GUIContent m_planarProjectionContent = new GUIContent( "Projection", "Biplanar samples only the two projections facing the normal most, at two height samples per step instead of three. The Coords output's Projection field carries the choice, and its Space field the space." );
		private readonly GUIContent m_skipLowWeightsContent = new GUIContent( "Skip Low Weights", "Branches around each projection's height fetch and skips it when its blend weight is zero. Cuts fetches per march step where one projection dominates, at the cost of a branch per projection per step." );
		private readonly GUIContent m_planarSpaceContent = new GUIContent( "Space", "Space the Triplanar projections are made in. Object keeps the pattern fixed to the mesh as it moves.\n\nFor Triplanar Custom, the space the Position, Normal and View Dir inputs are in. The Coords output's Space field carries it." );
		private readonly GUIContent m_defaultTilingContent = new GUIContent( "Default Tiling", "Projection tiling used while the Tiling port is unconnected. The Mapping UVs carry this tiling only, so apply each texture's own tiling and offset on top." );
		private readonly GUIContent m_defaultFalloffContent = new GUIContent( "Default Falloff", "Sharpness of the blend between projections, used while the Falloff port is unconnected. Matches the Falloff of Triplanar Sample." );
		private readonly GUIContent m_stochasticContrastContent = new GUIContent( "Stochastic Contrast", "Sharpens the blend between the three stochastic samples. At 1 they blend linearly, which flattens the relief where they meet." );
		private readonly GUIContent[] m_methodOptionsContent = { new GUIContent( "Linear" ), new GUIContent( "Relaxed Cone" ), new GUIContent( "Hierarchical" ) };
		private readonly GUIContent m_methodContent = new GUIContent( "Technique", "How the height field is marched. Not available for 3D textures.\n\nLinear steps through even layers, then refines between the last two.\n\nRelaxed Cone skips empty space with a relaxed cone map, then refines with a binary search.\n\nHierarchical skips empty space through the max-height mips of a hierarchical height map, then refines on the filtered height. It gives the best quality for its cost; the help box at the bottom compares them." );
		private readonly GUIContent m_coneChannelContent = new GUIContent( "Cone Channel", "Texture channel holding the cone ratio of the relaxed cone map." );
		// Step labels per method, indexed by POMMethod.
		private readonly GUIContent[] m_minSamplesContent = { new GUIContent( "Min Samples", "Fewest layers marched. With the View Angle Step Count, the count used when the surface is seen head-on; with Screen Space, the lowest the screen-space count goes." ),
			new GUIContent( "Min Cone Steps", "Fewest cone steps allowed, stopping early once converged. With the View Angle Step Count, the limit used when the surface is seen head-on; with Screen Space, the lowest the screen-space limit goes." ),
			new GUIContent( "Min Iterations", "Fewest traversal iterations allowed, stopping early once the ray hits. With the View Angle Step Count, the limit used when the surface is seen head-on; with Screen Space, the lowest the screen-space limit goes." ) };
		private readonly GUIContent[] m_maxSamplesContent = { new GUIContent( "Max Samples", "Most layers marched. With the View Angle Step Count, the count used at grazing angles; with Screen Space, the highest the screen-space count goes." ),
			new GUIContent( "Max Cone Steps", "Most cone steps allowed, stopping early once converged. With the View Angle Step Count, the limit used at grazing angles; with Screen Space, the highest the screen-space limit goes." ),
			new GUIContent( "Max Iterations", "Most traversal iterations allowed, stopping early once the ray hits. With the View Angle Step Count, the limit used at grazing angles; with Screen Space, the highest the screen-space limit goes. Stochastic and Triplanar need more than UV, as every copy adds cell walls." ) };
		private readonly GUIContent[] m_sidewallStepsContent = { new GUIContent( "Sidewall Steps", "Number of refinement steps done between the last two layers, smoothing the stepping on the sides of the extrusion. Used while the Sidewall Steps port is unconnected." ),
			new GUIContent( "Binary Steps", "Number of binary search refinement steps done after the cone search, stopping early once converged. Used while the Binary Steps port is unconnected." ),
			new GUIContent( "Refine Steps", "Number of refinement steps done on the filtered height within one texel of the traversal hit, smoothing its texel boxes. 0 keeps the box hit. Used while the Refine Steps port is unconnected." ) };
		private readonly GUIContent m_stepCountContent = new GUIContent( "Step Count", "How the step count is picked between Min and Max.\n\nScreen Space takes Steps per Pixel steps for every screen pixel the ray crosses at full depth, so distant and highly tiled surfaces take fewer steps.\n\nView Angle goes from Min to Max as the view gets steeper." );
		private readonly GUIContent m_stepsPerPixelContent = new GUIContent( "Steps per Pixel", "Steps taken for every screen pixel the ray crosses at full depth, clamped to Min and Max." );
		private readonly GUIContent m_defaultScaleContent = new GUIContent( "Default Scale", "Height scale used while the Scale port is unconnected." );
		private readonly GUIContent m_defaultRefPlaneContent = new GUIContent( "Default Ref Plane", "Starting reference height used while the Ref Plane port is unconnected. 0 deepens the ground, 1 raises it. Any value above 0 might cause distortions at steeper angles." );
		private readonly GUIContent m_arrayIndexContent = new GUIContent( "Array Index", "Texture array index, or 3D texture slice, used while its port is unconnected." );
		private readonly GUIContent m_clipEdgesContent = new GUIContent( "Clip Edges", "Clips the ends of the UVs to give a more 3D look at the edges, using the tiling given by the height map input." );
		private readonly GUIContent m_clipSilhouetteContent = new GUIContent( "Clip Silhouette", "Uses the UV coordinates to clip the effect along a curvature in the U or V axis, useful for cylinders. Works best with Clip Edges turned off. The vector below is the curvature used while the Curvature port is unconnected.\n\nIn the Triplanar mappings only X is used, as one curvature in every direction along the surface, in projection-space units." );
		private readonly GUIContent m_tangentBasisContent = new GUIContent( "Tangent Basis", "The space the height field is marched in.\n\nMesh uses the mesh tangents.\n\nTerrain matches Unity terrain (world XZ, Normal WS falls back to the mesh normal while unconnected) so terrain layers can be marched on a mesh.\n\nCustom takes a World To Tangent matrix with rows tangent, bitangent and normal, and falls back to Mesh while unconnected." );
		private readonly string[] m_channelTypeVal = { "r", "g", "b", "a" };

		[SerializeField]
		private int m_selectedChannelInt = 0;

		//[SerializeField]
		//private int m_minSamples = 8;

		//[SerializeField]
		//private int m_maxSamples = 16;
		[SerializeField]
		private InlineProperty m_inlineMinSamples = new InlineProperty( 8 );

		[SerializeField]
		private InlineProperty m_inlineMaxSamples = new InlineProperty( 16 );

		[SerializeField]
		private int m_sidewallSteps = 2;

		[SerializeField]
		private float m_defaultScale = 0.02f;

		[SerializeField]
		private float m_defaultRefPlane = 0f;

		[SerializeField]
		private bool m_clipEnds = false;

		[SerializeField]
		private Vector2 m_tiling = new Vector2( 1, 1 );

		[SerializeField]
		private bool m_useCurvature = false;

		[SerializeField]
		private Vector2 m_CurvatureVector = new Vector2( 0, 0 );

		[SerializeField]
		private POMTangentBasis m_tangentBasis = POMTangentBasis.Mesh;

		[SerializeField]
		private bool m_invertHeight = false;

		[SerializeField]
		private POMMapping m_mapping = POMMapping.UV;

		[SerializeField]
		private float m_stochasticContrast = 4f;

		[SerializeField]
		private POMPlanarSpace m_planarSpace = POMPlanarSpace.World;

		[SerializeField]
		private Vector2 m_defaultTiling = new Vector2( 1, 1 );

		[SerializeField]
		private float m_defaultFalloff = 1f;

		[SerializeField]
		private POMPlanarProjection m_planarProjection = POMPlanarProjection.Triplanar;

		[SerializeField]
		private bool m_skipLowWeights = false;

		[SerializeField]
		private POMMethod m_method = POMMethod.Layered;

		// Channel holding the cone ratio, Relaxed Cone only
		[SerializeField]
		private int m_coneChannelInt = 3;

		[SerializeField]
		private POMStepCount m_stepCount = POMStepCount.ScreenSpace;

		[SerializeField]
		private float m_stepsPerPixel = 1f;

		// Amount Skip Low Weights cuts from every Triplanar blend weight, 1/512, as in Triplanar Sample.
		private const string SkipThreshold = "0.001953125";
		private const string PomFunctionArgs = "( {0}, {1}, {2}, {3}, {4}, {5}, {6}, {7}, {8} )";
		private const string PomCustomFunctionArgs = "( {0}, {1}, {2}, {3}, {4}, {5}, {6}, {7}, {8}, {9}, {10}, {11}, {12} )";
		private const string PomCustomFunctionParams = ", float2 stochasticOffset1, float2 stochasticOffset2, float2 stochasticOffset3, float3 stochasticWeights";
		private const int MappingOutput = 2;
		private const string StochasticCoordsGUID = "67f1468ea4fc4d8ea7cbdae9a0fd6155";
		private const string TriplanarCoordsGUID = "730e4f579a19485aa3748cce7a47f075";
		private const string MissingMappingStructError = "{0} cannot find the {1} struct asset its Coords output carries.";
		private const string MappingStructClashError = "Struct type {0} is already declared in this shader with a different field list.";
		private const string PomSettingsType = "POMSettings";
		private const string PomSettingsDeclaration = "struct POMSettings\n{\n\tint minSamples;\n\tint maxSamples;\n\tint sidewallSteps;\n\tfloat parallax;\n\tfloat refPlane;\n\tfloat2 tiling;\n\tfloat2 curvature;\n\tfloat curvatureBias;\n\tfloat stochasticContrast;\n\tfloat4 heightMask;\n\tbool invertHeight;\n\tbool useCurvature;\n\tbool clipEdges;\n};";
		private const string ConeMaskParam = ", float4 coneMask";
		private const string TexelSizeParam = ", float4 texelSize";
		private const string LayeredTechniqueMessage = "Linear marches evenly spaced layers. It works with any height map, texture type and mapping, and its fetches run in parallel, but it misses thin features and shows stair steps on the sides unless the step count is high.";
		private const string RelaxedConeTechniqueMessage = "Relaxed Cone jumps through empty space with a relaxed cone map. Each step waits on the previous fetch, so it is usually not faster than Linear at the same step count, but it needs fewer steps to reach the same or better quality. It needs a generated cone map and converges slowly at grazing angles.";
		private const string HierarchicalTechniqueMessage = "Hierarchical is the best technique. It skips empty space through the max-height mips of a hierarchical height map without stepping over features, so thin details and grazing angles hold up at a few iterations. It only works with 2D textures and 2D arrays.";
		private const string ConservativeRefPlaneMessage = "Ref Plane raises the surface above the geometry, which breaks the Conservative option of Write Depth and shows as blocks where other objects intersect. Set Ref Plane to 0 or turn Conservative off.";
		private const string HierarchicalMessage = "Hierarchical needs a hierarchical height map, a regular height map will not work.\n\nTo generate one, select the height map in the Project window and run Assets > Amplify Shader Tools > Generate Hierarchical Height Map. The height is read from the Blue channel, or from the only channel of a single channel texture. It is saved next to the source as <name>_qdm.asset, with the height in Red.";
		private const string HierarchicalArrayMessage = "Hierarchical needs a hierarchical height map array, a regular texture array will not work.\n\nTo build one, use Window > Amplify Shader Editor > Texture Array Creator with Hierarchical turned on.";
		// @diogo: the linear cone and binary loops stop once converged, below this depth fraction
		private const string ReliefConvergedStep = "0.001";
		private const string ReliefDepthRead = "( settings.invertHeight ? dot( tex, settings.heightMask ) : 1.0 - dot( tex, settings.heightMask ) )";
		// @diogo: Clip Silhouette scales the height, so the read only becomes a depth after it
		private const string ReliefCurvedDepthRead = "( 1.0 - ( settings.invertHeight ? 1.0 - dot( tex, settings.heightMask ) : dot( tex, settings.heightMask ) ) * ( 1 - curvatureZ ) )";
		private string m_functionBody = string.Empty;
		private string m_functionName = string.Empty;

		//private const string WorldDirVarStr = "worldViewDir";

		private InputPort m_uvPort;
		private InputPort m_texPort;
		private InputPort m_ssPort;
		private InputPort m_scalePort;
		private InputPort m_minSamplesPort;
		private InputPort m_maxSamplesPort;
		private InputPort m_sidewallStepsPort;
		private InputPort m_refPlanePort;
		private InputPort m_curvaturePort;
		private InputPort m_arrayIndexPort;
		private InputPort m_terrainNormalPort;
		private InputPort m_worldToTangentPort;
		private InputPort[] m_stochasticInputPorts;
		private InputPort m_tilingPort;
		private InputPort m_falloffPort;
		private InputPort[] m_planarInputPorts;

		private OutputPort m_pomUVPort;

		private Vector4Node m_texCoordsHelper;
		private Vector4Node m_texelSizeHelper;

		private AmplifyShaderStruct[] m_mappingStructs = new AmplifyShaderStruct[ 2 ];

		// Selected mapping, or the one it falls back to while it cannot apply.
		private POMMapping Mapping
		{
			get
			{
				return EffectiveMapping( m_mapping, m_planarProjection, m_texPort.DataType == WirePortDataType.SAMPLER3D, m_stochasticInputPorts, m_planarInputPorts );
			}
		}

		// The selected mapping, or the one it falls back to while it cannot apply: UV for 3D textures and for
		// Stochastic Custom with an unconnected input, Triplanar for Triplanar Custom with one. The last
		// stochastic port is the Weights input Triplanar Custom shares with the Triplanar projection.
		internal static POMMapping EffectiveMapping( POMMapping selected, POMPlanarProjection projection, bool texture3D, InputPort[] stochasticPorts, InputPort[] planarPorts )
		{
			POMMapping mapping = selected;
			if ( texture3D )
			{
				mapping = POMMapping.UV;
			}
			else if ( mapping == POMMapping.StochasticCustom )
			{
				for ( int i = 0; i < stochasticPorts.Length; i++ )
				{
					if ( !stochasticPorts[ i ].IsConnected )
					{
						mapping = POMMapping.UV;
					}
				}
			}
			else if ( mapping == POMMapping.TriplanarCustom )
			{
				bool connected = !UsesWeightsInput( mapping, projection ) || stochasticPorts[ stochasticPorts.Length - 1 ].IsConnected;
				for ( int i = 0; i < planarPorts.Length; i++ )
				{
					if ( !planarPorts[ i ].IsConnected )
					{
						connected = false;
					}
				}

				if ( !connected )
				{
					mapping = POMMapping.Triplanar;
				}
			}
			return mapping;
		}

		// Selected method, or Layered for 3D textures, which the other methods cannot read.
		private POMMethod Method
		{
			get
			{
				return ( m_texPort.DataType == WirePortDataType.SAMPLER2D || m_texPort.DataType == WirePortDataType.SAMPLER2DARRAY ) ? m_method : POMMethod.Layered;
			}
		}

		// The mapping the ports and inspector rows are laid out for: the selected one, or UV for 3D textures.
		private POMMapping PortMapping
		{
			get
			{
				return ( m_texPort.DataType == WirePortDataType.SAMPLER3D ) ? POMMapping.UV : m_mapping;
			}
		}

		// The struct the Coords output carries, or null in UV and while its asset cannot be found.
		internal StructDefinitionData MappingStructDefinition
		{
			get
			{
				return MappingDefinition( m_mappingStructs, m_mapping );
			}
		}

		// Reads a saved mapping name into mapping. legacy is set for the names saved before Mapping replaced
		// Stochastic Tiling, which only wrote the contrast after them.
		internal static bool TryParseMapping( string token, out POMMapping mapping, out bool legacy )
		{
			bool parsed = true;
			mapping = POMMapping.UV;
			legacy = false;

			// @diogo: Off, BuiltIn and Custom are the unreleased Stochastic Tiling names
			if ( token == "Off" )
			{
				legacy = true;
			}
			else if ( token == "BuiltIn" )
			{
				mapping = POMMapping.Stochastic;
				legacy = true;
			}
			else if ( token == "Custom" )
			{
				mapping = POMMapping.StochasticCustom;
				legacy = true;
			}
			else if ( Enum.IsDefined( typeof( POMMapping ), token ) )
			{
				mapping = ( POMMapping )Enum.Parse( typeof( POMMapping ), token );
			}
			else
			{
				parsed = false;
			}
			return parsed;
		}

		internal static bool IsPlanar( POMMapping mapping )
		{
			return mapping == POMMapping.Triplanar || mapping == POMMapping.TriplanarCustom;
		}

		internal static bool IsBiplanar( POMMapping mapping, POMPlanarProjection projection )
		{
			return IsPlanar( mapping ) && projection == POMPlanarProjection.Biplanar;
		}

		// Whether the mapping has a Falloff to blend its projections with; Triplanar Custom with the Triplanar
		// projection takes its weights as given.
		internal static bool UsesFalloff( POMMapping mapping, POMPlanarProjection projection )
		{
			return mapping == POMMapping.Triplanar || ( mapping == POMMapping.TriplanarCustom && projection == POMPlanarProjection.Biplanar );
		}

		// Whether the mapping reads its projection weights from the Weights input. A Biplanar Custom one keeps
		// computing them from the normal, since their remap is what hides the seam where the axes switch.
		internal static bool UsesWeightsInput( POMMapping mapping, POMPlanarProjection projection )
		{
			return mapping == POMMapping.TriplanarCustom && projection == POMPlanarProjection.Triplanar;
		}

		// Which struct asset the Coords output carries: 0 Stochastic, 1 Triplanar for both projections, -1 none for UV.
		internal static int MappingFamily( POMMapping mapping )
		{
			int family = -1;
			if ( mapping == POMMapping.Stochastic || mapping == POMMapping.StochasticCustom )
			{
				family = 0;
			}
			else if ( IsPlanar( mapping ) )
			{
				family = 1;
			}
			return family;
		}

		internal static string MappingFamilyName( int family )
		{
			return ( family == 0 ) ? "StochasticCoords" : "TriplanarCoords";
		}

		// The struct the Coords output carries for a mapping, or null for UV and while its asset cannot be
		// found. Loaded assets are kept in the node's two-slot cache.
		internal static StructDefinitionData MappingDefinition( AmplifyShaderStruct[] cache, POMMapping mapping )
		{
			StructDefinitionData definition = null;
			int family = MappingFamily( mapping );
			if ( family >= 0 )
			{
				if ( cache[ family ] == null )
				{
					string guid = ( family == 0 ) ? StochasticCoordsGUID : TriplanarCoordsGUID;
					cache[ family ] = AssetDatabase.LoadAssetAtPath<AmplifyShaderStruct>( AssetDatabase.GUIDToAssetPath( guid ) );
				}

				if ( cache[ family ] != null )
				{
					definition = cache[ family ].Definition;
				}
			}
			return definition;
		}

		protected override void CommonInit( int uniqueId )
		{
			base.CommonInit( uniqueId );
			AddInputPort( WirePortDataType.FLOAT2, false, "UV",-1,MasterNodePortCategory.Fragment,0);
			AddInputPort( WirePortDataType.SAMPLER2D, false, "Tex", -1, MasterNodePortCategory.Fragment, 1 );
			AddInputPort( WirePortDataType.SAMPLERSTATE, false, "SS", -1, MasterNodePortCategory.Fragment, 7 );
			AddInputPort( WirePortDataType.FLOAT, false, "Scale", -1, MasterNodePortCategory.Fragment, 2 );
			AddInputPort( WirePortDataType.INT, false, "Min Samples", -1, MasterNodePortCategory.Fragment, 8 );
			AddInputPort( WirePortDataType.INT, false, "Max Samples", -1, MasterNodePortCategory.Fragment, 9 );
			AddInputPort( WirePortDataType.INT, false, "Sidewall Steps", -1, MasterNodePortCategory.Fragment, 10 );
			AddInputPort( WirePortDataType.FLOAT, false, "Ref Plane", -1, MasterNodePortCategory.Fragment, 4 );
			AddInputPort( WirePortDataType.FLOAT2, false, "Curvature", -1, MasterNodePortCategory.Fragment, 5 );
			AddInputPort( WirePortDataType.FLOAT, false, ArrayIndexStr, -1, MasterNodePortCategory.Fragment, 6 );
			AddInputPort( WirePortDataType.FLOAT3, false, "Normal WS", -1, MasterNodePortCategory.Fragment, 11 );
			AddInputPort( WirePortDataType.FLOAT3x3, false, "World To Tangent", -1, MasterNodePortCategory.Fragment, 12 );
			AddInputPort( WirePortDataType.FLOAT2, false, "UV1", -1, MasterNodePortCategory.Fragment, 13 );
			AddInputPort( WirePortDataType.FLOAT2, false, "UV2", -1, MasterNodePortCategory.Fragment, 14 );
			AddInputPort( WirePortDataType.FLOAT2, false, "UV3", -1, MasterNodePortCategory.Fragment, 15 );
			AddInputPort( WirePortDataType.FLOAT3, false, "Weights", -1, MasterNodePortCategory.Fragment, 16 );
			AddInputPort( WirePortDataType.FLOAT2, false, "Tiling", -1, MasterNodePortCategory.Fragment, 17 );
			AddInputPort( WirePortDataType.FLOAT, false, "Falloff", -1, MasterNodePortCategory.Fragment, 18 );
			AddInputPort( WirePortDataType.FLOAT3, false, "Position", -1, MasterNodePortCategory.Fragment, 19 );
			AddInputPort( WirePortDataType.FLOAT3, false, "Normal", -1, MasterNodePortCategory.Fragment, 20 );
			AddInputPort( WirePortDataType.FLOAT3, false, "View Dir", -1, MasterNodePortCategory.Fragment, 21 );

			AddOutputPort( WirePortDataType.FLOAT2, "Out" );
			AddOutputPort( WirePortDataType.FLOAT, "Depth" );
			AddOutputPort( WirePortDataType.STRUCT, "Coords" );

			m_uvPort = GetInputPortByUniqueId( 0 );
			m_texPort = GetInputPortByUniqueId( 1 );
			m_texPort.CreatePortRestrictions( WirePortDataType.SAMPLER2D, WirePortDataType.SAMPLER3D, WirePortDataType.SAMPLER2DARRAY );
			m_ssPort = GetInputPortByUniqueId( 7 );
			m_ssPort.CreatePortRestrictions( WirePortDataType.SAMPLERSTATE );
			m_scalePort = GetInputPortByUniqueId( 2 );
			m_refPlanePort = GetInputPortByUniqueId( 4 );
			m_pomUVPort = m_outputPorts[ 0 ];
			m_curvaturePort = GetInputPortByUniqueId( 5 );
			m_arrayIndexPort = GetInputPortByUniqueId( 6 );
			m_minSamplesPort = GetInputPortByUniqueId( 8 );
			m_maxSamplesPort = GetInputPortByUniqueId( 9 );
			m_sidewallStepsPort = GetInputPortByUniqueId( 10 );
			m_terrainNormalPort = GetInputPortByUniqueId( 11 );
			m_worldToTangentPort = GetInputPortByUniqueId( 12 );
			m_stochasticInputPorts = new InputPort[] { GetInputPortByUniqueId( 13 ), GetInputPortByUniqueId( 14 ), GetInputPortByUniqueId( 15 ), GetInputPortByUniqueId( 16 ) };
			m_tilingPort = GetInputPortByUniqueId( 17 );
			m_falloffPort = GetInputPortByUniqueId( 18 );
			m_planarInputPorts = new InputPort[] { GetInputPortByUniqueId( 19 ), GetInputPortByUniqueId( 20 ), GetInputPortByUniqueId( 21 ) };

			m_scalePort.FloatInternalData = 0.02f;
			m_useInternalPortData = false;
			m_textLabelWidth = 130;
			m_autoWrapProperties = true;
			m_curvaturePort.Visible = false;
			m_arrayIndexPort.Visible = false;
			m_terrainNormalPort.Visible = false;
			m_worldToTangentPort.Visible = false;
			for ( int i = 0; i < m_stochasticInputPorts.Length; i++ )
			{
				m_stochasticInputPorts[ i ].Visible = false;
			}
			m_tilingPort.Visible = false;
			m_falloffPort.Visible = false;
			for ( int i = 0; i < m_planarInputPorts.Length; i++ )
			{
				m_planarInputPorts[ i ].Visible = false;
			}

			for ( int i = MappingOutput; i < m_outputPorts.Count; i++ )
			{
				m_outputPorts[ i ].Visible = false;
			}
			UpdateSampler();
		}

		public override void OnInputPortConnected( int portId, int otherNodeId, int otherPortId, bool activateNode = true )
		{
			base.OnInputPortConnected( portId, otherNodeId, otherPortId, activateNode );
			WirePortDataType texType = m_texPort.DataType;
			m_texPort.MatchPortToConnection();
			UpdateIndexPort();
			if ( m_texPort.DataType != texType )
			{
				UpdateMappingPorts();
				UpdateMethodPorts();
			}
		}

		public override void OnConnectedOutputNodeChanges( int outputPortId, int otherNodeId, int otherPortId, string name, WirePortDataType type )
		{
			base.OnConnectedOutputNodeChanges( outputPortId, otherNodeId, otherPortId, name, type );
			WirePortDataType texType = m_texPort.DataType;
			m_texPort.MatchPortToConnection();
			UpdateIndexPort();
			if ( m_texPort.DataType != texType )
			{
				UpdateMappingPorts();
				UpdateMethodPorts();
			}
		}

		public override void PropagateNodeData( NodeData nodeData, ref MasterNodeDataCollector dataCollector )
		{
			base.PropagateNodeData( nodeData, ref dataCollector );
			// @diogo: without Depth the surface march forces o.Normal, so every world-normal read must go through WorldNormalVector
			if ( !dataCollector.IsTemplate && !m_outputPorts[ 1 ].IsConnected )
			{
				dataCollector.DirtyNormal = true;
			}
		}

		public override void DrawProperties()
		{
			base.DrawProperties();

			EditorGUI.BeginDisabledGroup( m_texPort.DataType == WirePortDataType.SAMPLER3D );
			EditorGUI.BeginChangeCheck();
			m_method = ( POMMethod )EditorGUILayoutPopup( m_methodContent, ( int )m_method, m_methodOptionsContent );
			if ( EditorGUI.EndChangeCheck() )
			{
				UpdateMethodPorts();
			}
			EditorGUI.EndDisabledGroup();
			POMMethod method = Method;

			EditorGUI.BeginChangeCheck();
			m_selectedChannelInt = EditorGUILayoutPopup( m_channelContent, m_selectedChannelInt, m_channelOptionsContent );
			if ( EditorGUI.EndChangeCheck() )
			{
				UpdateSampler();
			}
			if ( method == POMMethod.RelaxedCone )
			{
				m_coneChannelInt = EditorGUILayoutPopup( m_coneChannelContent, m_coneChannelInt, m_channelOptionsContent );
			}
			m_invertHeight = EditorGUILayoutToggle( m_invertContent, m_invertHeight );

			EditorGUI.BeginDisabledGroup( m_texPort.DataType == WirePortDataType.SAMPLER3D );
			EditorGUI.BeginChangeCheck();
			m_mapping = ( POMMapping )EditorGUILayoutPopup( m_mappingContent, ( int )m_mapping, m_mappingOptionsContent );
			if ( EditorGUI.EndChangeCheck() )
			{
				UpdateMappingPorts();
			}
			EditorGUI.EndDisabledGroup();
			POMMapping mapping = Mapping;
			bool planar = IsPlanar( mapping );
			if ( mapping == POMMapping.Stochastic )
			{
				m_stochasticContrast = EditorGUILayoutSlider( m_stochasticContrastContent, m_stochasticContrast, 1, 16 );
			}

			if ( planar )
			{
				EditorGUI.BeginChangeCheck();
				m_planarProjection = ( POMPlanarProjection )EditorGUILayoutEnumPopup( m_planarProjectionContent, m_planarProjection );
				if ( EditorGUI.EndChangeCheck() )
				{
					UpdateMappingPorts();
				}
				m_skipLowWeights = EditorGUILayoutToggle( m_skipLowWeightsContent, m_skipLowWeights );
			}

			if ( IsPlanar( mapping ) )
			{
				m_planarSpace = ( POMPlanarSpace )EditorGUILayoutEnumPopup( m_planarSpaceContent, m_planarSpace );
			}

			if ( planar )
			{
				EditorGUI.BeginDisabledGroup( m_tilingPort.IsConnected );
				Vector2 defaultTiling = EditorGUILayout.Vector2Field( m_defaultTilingContent, m_defaultTiling );
				if ( defaultTiling != m_defaultTiling )
				{
					UndoRecordObject( "Changing value " + m_defaultTilingContent.text + " on node " + m_nodeAttribs.Name );
					m_defaultTiling = defaultTiling;
				}
				EditorGUI.EndDisabledGroup();
			}

			if ( UsesFalloff( mapping, m_planarProjection ) )
			{
				EditorGUI.BeginDisabledGroup( m_falloffPort.IsConnected );
				m_defaultFalloff = EditorGUILayoutFloatField( m_defaultFalloffContent, m_defaultFalloff );
				EditorGUI.EndDisabledGroup();
			}
			//EditorGUIUtility.labelWidth = 105;

			EditorGUI.BeginDisabledGroup(m_scalePort.IsConnected );
			m_defaultScale = EditorGUILayoutSlider( m_defaultScaleContent, m_defaultScale, 0, 1 );
			EditorGUI.EndDisabledGroup();

			//m_minSamples = EditorGUILayoutIntSlider( "Min Samples", m_minSamples, 1, 128 );
			UndoParentNode inst = this;
			GUIContent minSamplesContent = m_minSamplesContent[ ( int )method ];
			EditorGUI.BeginDisabledGroup( m_minSamplesPort.IsConnected );
			m_inlineMinSamples.CustomDrawer( ref inst, ( x ) => { m_inlineMinSamples.IntValue = EditorGUILayoutIntSlider( minSamplesContent, m_inlineMinSamples.IntValue, 1, 128 ); }, minSamplesContent.text );
			EditorGUI.EndDisabledGroup();

			//m_maxSamples = EditorGUILayoutIntSlider( "Max Samples", m_maxSamples, 1, 128 );
			GUIContent maxSamplesContent = m_maxSamplesContent[ ( int )method ];
			EditorGUI.BeginDisabledGroup( m_maxSamplesPort.IsConnected );
			m_inlineMaxSamples.CustomDrawer( ref inst, ( x ) => { m_inlineMaxSamples.IntValue = EditorGUILayoutIntSlider( maxSamplesContent, m_inlineMaxSamples.IntValue, 1, 128 ); }, maxSamplesContent.text );
			EditorGUI.EndDisabledGroup();

			EditorGUI.BeginDisabledGroup( m_sidewallStepsPort.IsConnected );
			m_sidewallSteps = EditorGUILayoutIntSlider( m_sidewallStepsContent[ ( int )method ], m_sidewallSteps, 0, 10 );
			EditorGUI.EndDisabledGroup();

			m_stepCount = ( POMStepCount )EditorGUILayoutEnumPopup( m_stepCountContent, m_stepCount );
			if ( m_stepCount == POMStepCount.ScreenSpace )
			{
				m_stepsPerPixel = EditorGUILayoutSlider( m_stepsPerPixelContent, m_stepsPerPixel, 0.1f, 4 );
			}

			EditorGUI.BeginDisabledGroup( m_refPlanePort.IsConnected );
			m_defaultRefPlane = EditorGUILayoutSlider( m_defaultRefPlaneContent, m_defaultRefPlane, 0, 1 );
			EditorGUI.EndDisabledGroup();
			if ( BreaksConservativeDepth() )
			{
				EditorGUILayout.HelpBox( ConservativeRefPlaneMessage, MessageType.Warning );
			}
			//EditorGUIUtility.labelWidth = m_textLabelWidth;

			if( m_arrayIndexPort.Visible && !m_arrayIndexPort.IsConnected )
			{
				m_arrayIndexPort.FloatInternalData = EditorGUILayoutFloatField( m_arrayIndexContent, m_arrayIndexPort.FloatInternalData );
			}

			//float cached = EditorGUIUtility.labelWidth;
			//EditorGUIUtility.labelWidth = 70;
			if ( !planar )
			{
				m_clipEnds = EditorGUILayoutToggle( m_clipEdgesContent, m_clipEnds );
				//EditorGUIUtility.labelWidth = -1;
				//EditorGUIUtility.labelWidth = 100;
				//EditorGUILayout.BeginHorizontal();
				//EditorGUI.BeginDisabledGroup( !m_clipEnds );
				//m_tiling = EditorGUILayout.Vector2Field( string.Empty, m_tiling );
				//EditorGUI.EndDisabledGroup();
				//EditorGUILayout.EndHorizontal();
				//EditorGUIUtility.labelWidth = cached;
			}

			EditorGUI.BeginChangeCheck();
			m_useCurvature = EditorGUILayoutToggle( m_clipSilhouetteContent, m_useCurvature );
			if ( EditorGUI.EndChangeCheck() )
			{
				UpdateCurvaturePort();
			}

			EditorGUI.BeginDisabledGroup( !( m_useCurvature && !m_curvaturePort.IsConnected ) );
			m_CurvatureVector = EditorGUILayoutVector2Field( string.Empty, m_CurvatureVector );
			EditorGUI.EndDisabledGroup();

			if ( !planar )
			{
				EditorGUI.BeginChangeCheck();
				m_tangentBasis = ( POMTangentBasis )EditorGUILayoutEnumPopup( m_tangentBasisContent, m_tangentBasis );
				if ( EditorGUI.EndChangeCheck() )
				{
					UpdateTangentBasisPorts();
				}
			}

			if ( !m_texPort.IsConnected )
			{
				EditorGUILayout.HelpBox( "Tex must be connected to a Texture Object for this node to work.", MessageType.Warning );
			}

			if ( method == POMMethod.RelaxedCone )
			{
				EditorGUILayout.HelpBox( "Relaxed Cone needs a relaxed cone map, a regular height map will not work.\n\nTo generate one, select the height map in the Project window and run Assets > Amplify Shader Tools > Generate Relaxed Cone Map. The height is read from the Blue channel, or from the only channel of a single channel texture. It is saved next to the source as <name>_rcm.tga, with the height in RGB and the cone ratio in Alpha, which match the default Channel and Cone Channel.", MessageType.Warning );
			}

			if ( method == POMMethod.Hierarchical )
			{
				EditorGUILayout.HelpBox( ( m_texPort.DataType == WirePortDataType.SAMPLER2DARRAY ) ? HierarchicalArrayMessage : HierarchicalMessage, MessageType.Warning );
			}

			string techniqueMessage = LayeredTechniqueMessage;
			switch ( method )
			{
				case POMMethod.RelaxedCone: techniqueMessage = RelaxedConeTechniqueMessage; break;
				case POMMethod.Hierarchical: techniqueMessage = HierarchicalTechniqueMessage; break;
			}
			EditorGUILayout.HelpBox( techniqueMessage, MessageType.Info );
		}

		// Names the step ports after the effective method's units.
		private void UpdateMethodPorts()
		{
			int method = ( int )Method;
			m_minSamplesPort.Name = m_minSamplesContent[ method ].text;
			m_maxSamplesPort.Name = m_maxSamplesContent[ method ].text;
			m_sidewallStepsPort.Name = m_sidewallStepsContent[ method ].text;
			m_sizeIsDirty = true;
		}

		private void UpdateIndexPort()
		{
			m_arrayIndexPort.Visible = m_texPort.DataType != WirePortDataType.SAMPLER2D;
			if( m_arrayIndexPort.Visible )
			{
				m_arrayIndexPort.Name = m_texPort.DataType == WirePortDataType.SAMPLER3D ? Tex3DSliceStr : ArrayIndexStr;
			}
			SizeIsDirty = true;
		}

		private void UpdateSampler()
		{
			m_texPort.Name = "Tex (" + m_channelTypeVal[ m_selectedChannelInt ].ToUpper() + ")";
		}

		private void UpdateCurvaturePort()
		{
			if ( m_useCurvature )
			{
				m_curvaturePort.Visible = true;
			}
			else
			{
				m_curvaturePort.Visible = false;
			}

			m_sizeIsDirty = true;
		}

		private void UpdateTangentBasisPorts()
		{
			bool planar = IsPlanar( PortMapping );
			SetTangentBasisPortVisible( m_terrainNormalPort, !planar && m_tangentBasis == POMTangentBasis.Terrain );
			SetTangentBasisPortVisible( m_worldToTangentPort, !planar && m_tangentBasis == POMTangentBasis.Custom );
			m_sizeIsDirty = true;
		}

		private void SetTangentBasisPortVisible( InputPort port, bool visible )
		{
			if ( !visible && port.Visible && port.IsConnected )
			{
				m_containerGraph.DeleteConnection( true, UniqueId, port.PortId, false, true );
			}
			port.Visible = visible;
		}

		private void SetMappingOutputVisible( OutputPort port, bool visible )
		{
			if ( !visible && port.IsConnected )
			{
				m_containerGraph.DeleteConnection( false, UniqueId, port.PortId, false, true );
			}
			port.Visible = visible;
		}

		// Shows the ports of the selected mapping rather than the effective one, so Custom ports stay
		// visible to be wired while they are still unconnected. A 3D texture counts as UV, its only mapping.
		private void UpdateMappingPorts()
		{
			POMMapping mapping = PortMapping;
			bool planar = IsPlanar( mapping );
			bool planarCustom = mapping == POMMapping.TriplanarCustom;
			SetTangentBasisPortVisible( m_uvPort, !planar );
			for ( int i = 0; i < m_stochasticInputPorts.Length; i++ )
			{
				bool weights = i == m_stochasticInputPorts.Length - 1;
				SetTangentBasisPortVisible( m_stochasticInputPorts[ i ], mapping == POMMapping.StochasticCustom || ( weights && UsesWeightsInput( mapping, m_planarProjection ) ) );
			}
			SetTangentBasisPortVisible( m_tilingPort, planar );
			SetTangentBasisPortVisible( m_falloffPort, UsesFalloff( mapping, m_planarProjection ) );
			for ( int i = 0; i < m_planarInputPorts.Length; i++ )
			{
				SetTangentBasisPortVisible( m_planarInputPorts[ i ], planarCustom );
			}

			OutputPort mappingPort = m_outputPorts[ MappingOutput ];
			string structName = mappingPort.StructName;
			if ( mapping != POMMapping.UV )
			{
				StructDefinitionData definition = MappingDefinition( m_mappingStructs, mapping );
				structName = ( definition != null ) ? definition.CodeName : string.Empty;
			}

			if ( structName != mappingPort.StructName && mappingPort.IsConnected )
			{
				m_containerGraph.DeleteConnection( false, UniqueId, mappingPort.PortId, false, true );
			}
			mappingPort.ChangeType( WirePortDataType.STRUCT, structName, false );

			SetMappingOutputVisible( m_outputPorts[ 0 ], !planar );
			SetMappingOutputVisible( mappingPort, mapping != POMMapping.UV );
			UpdateCurvaturePort();
			UpdateTangentBasisPorts();
			m_sizeIsDirty = true;
		}

		public override void OnNodeLogicUpdate( DrawInfo drawInfo )
		{
			base.OnNodeLogicUpdate( drawInfo );
			CheckCustomSamplerUsable();
		}

		// @diogo: the wired sampler state only reaches codegen through the macro path, which
		// plain 2D textures skip entirely
		private void CheckCustomSamplerUsable()
		{
			bool usesMacros = ( UIUtils.CurrentWindow.OutsideGraph.SamplingMacros || m_texPort.DataType == WirePortDataType.SAMPLER2DARRAY ) && !GeneratorUtils.IsLegacyTemplateSampler( m_texPort );
			if ( !usesMacros && m_ssPort.IsConnected && ContainerGraph.CurrentShaderFunction == null )
			{
				ShowTab( NodeMessageType.Warning, SamplerStateNode.MessageCustomSamplerIgnored );
			}
			else if ( BreaksConservativeDepth() )
			{
				ShowTab( NodeMessageType.Warning, ConservativeRefPlaneMessage );
			}
			else
			{
				HideTab();
			}
		}

		// True when the Depth output can land in front of the geometry while the template promises it never does.
		private bool BreaksConservativeDepth()
		{
			return m_outputPorts[ 1 ].IsConnected && ( m_refPlanePort.IsConnected || m_defaultRefPlane != 0 ) &&
				UIUtils.CurrentWindow.OutsideGraph.CurrentMasterNode is TemplateMultiPassMasterNode masterNode &&
				masterNode.SubShaderOptions.TryGetOptionSelection( "Write Depth", out string writeDepth ) && writeDepth != "Force Off" &&
				masterNode.SubShaderOptions.TryGetOptionSelection( "Conservative", out string conservative ) && conservative == "true";
		}

		public override string GenerateShaderForOutput( int outputId, ref MasterNodeDataCollector dataCollector, bool ignoreLocalvar )
		{
			if( !m_texPort.IsConnected )
			{
				UIUtils.ShowMessage( UniqueId, "Parallax Occlusion Mapping node only works if a Texture Object is connected to its Tex (R) port" );
				return m_outputPorts[ outputId ].ErrorValue;
			}
			if ( m_outputPorts[ outputId ].IsLocalValue( dataCollector.PortCategory ) )
			{
				return m_outputPorts[ outputId ].LocalValue( dataCollector.PortCategory );
			}
			base.GenerateShaderForOutput( outputId, ref dataCollector, ignoreLocalvar );
			ParentGraph outsideGraph = UIUtils.CurrentWindow.OutsideGraph;
			// @diogo: a template-declared legacy sampler can only be sampled through the texXD intrinsics (#241)
			bool legacySampler = GeneratorUtils.IsLegacyTemplateSampler( m_texPort );

			string arrayIndex = m_arrayIndexPort.Visible?m_arrayIndexPort.GeneratePortInstructions( ref dataCollector ):"0";
			POMMapping mapping = Mapping;
			bool planar = IsPlanar( mapping );
			POMMethod method = Method;

			// @diogo: in planar mappings this carries the projection-space position the march starts from
			string textcoords = string.Empty;
			if ( !planar )
			{
				textcoords = m_uvPort.GeneratePortInstructions( ref dataCollector );
			}
			if( m_texPort.DataType == WirePortDataType.SAMPLER3D )
			{
				string texName = "pomTexCoord" + OutputId;
				dataCollector.AddLocalVariable( UniqueId, CurrentPrecisionType, WirePortDataType.FLOAT3, texName, string.Format( "float3({0},{1})", textcoords, arrayIndex ) );
				textcoords = texName;
			}

			bool isHDRP = ( dataCollector.IsSRP && dataCollector.CurrentSRPType == TemplateSRPType.HDRP );
			bool isURP = ( dataCollector.IsSRP && dataCollector.CurrentSRPType == TemplateSRPType.URP );

			string texture = m_texPort.GeneratePortInstructions( ref dataCollector );
			if ( planar )
			{
				if ( method == POMMethod.Layered )
				{
					GeneratePlanarPOMFunction( ref dataCollector, IsBiplanar( mapping, m_planarProjection ), m_useCurvature, m_skipLowWeights );
				}
				else if ( method == POMMethod.Hierarchical )
				{
					GeneratePlanarHierarchicalFunction( ref dataCollector, IsBiplanar( mapping, m_planarProjection ), m_useCurvature, m_skipLowWeights );
				}
				else
				{
					GeneratePlanarConeFunction( ref dataCollector, IsBiplanar( mapping, m_planarProjection ), m_useCurvature, m_skipLowWeights );
				}
			}
			else
			{
				if ( method == POMMethod.Layered )
				{
					GeneratePOMfunction( ref dataCollector );
				}
				else if ( method == POMMethod.Hierarchical )
				{
					GenerateHierarchicalFunction( ref dataCollector, mapping, m_clipEnds );
				}
				else
				{
					GenerateConeFunction( ref dataCollector, mapping, m_clipEnds );
				}
			}
			bool customBasis = !planar && ( m_tangentBasis == POMTangentBasis.Terrain || ( m_tangentBasis == POMTangentBasis.Custom && m_worldToTangentPort.IsConnected ) );
			bool meshTangentView = !customBasis && !planar;
			bool clipEdges = m_clipEnds && !planar;
			bool useCurvature = m_useCurvature;
			// @diogo: the cone step has no ray bias to apply, nor has the hierarchical traversal, whose ray
			// stays straight
			bool curvatureBias = useCurvature && method != POMMethod.RelaxedCone && method != POMMethod.Hierarchical;

			string scale = m_defaultScale.ToString();
			if( m_scalePort.IsConnected )
			{
				scale = m_scalePort.GeneratePortInstructions( ref dataCollector );
			}

			string positionCS = "pomClipPos" + OutputId;
			string positionWS = string.Empty;

			bool depthUsed = ( outputId == 1 || m_outputPorts[ 1 ].IsConnected );
			if ( depthUsed )
			{
				if ( dataCollector.IsTemplate )
				{
					positionWS = dataCollector.TemplateDataCollectorInstance.GetPosition( isHDRP ? PositionNode.Space.RelativeWorld : PositionNode.Space.World );
				}
				else
				{
					positionWS = GeneratorUtils.GenerateWorldPosition( ref dataCollector, UniqueId );
				}
			}

			string viewDirTS = string.Empty;
			string viewDirWS = string.Empty;
			if ( depthUsed )
			{
				if ( dataCollector.IsSRP )
				{
					string camViewWS = dataCollector.TemplateDataCollectorInstance.GetViewDir( CurrentPrecisionType, space: ViewSpace.World );
					string camViewTS = !meshTangentView ? string.Empty : dataCollector.TemplateDataCollectorInstance.GetViewDir( CurrentPrecisionType, space: ViewSpace.Tangent );

					if ( isURP )
					{
						// In the shadow caster UNITY_MATRIX_VP is rebound to the light, so the parallax must
						// march along the light, not the camera. _LightDirection (directional) / _LightPosition
						// (punctual) point surface->light, matching the surface->eye convention used below. The
						// pass is selected by the preprocessor so the same fragment code is valid in every pass.
						string viewBody = string.Empty;
						IOUtils.AddFunctionHeader( ref viewBody, "inline float3 POMViewDirWorld( float3 positionWS, float3 cameraViewWS )" );
						IOUtils.AddFunctionLine( ref viewBody, "#if ( SHADERPASS == SHADERPASS_SHADOWCASTER )" );
						IOUtils.AddFunctionLine( ref viewBody, "#if defined( _CASTING_PUNCTUAL_LIGHT_SHADOW )" );
						IOUtils.AddFunctionLine( ref viewBody, "return normalize( _LightPosition - positionWS );" );
						IOUtils.AddFunctionLine( ref viewBody, "#else" );
						IOUtils.AddFunctionLine( ref viewBody, "return _LightDirection;" );
						IOUtils.AddFunctionLine( ref viewBody, "#endif" );
						IOUtils.AddFunctionLine( ref viewBody, "#else" );
						IOUtils.AddFunctionLine( ref viewBody, "return cameraViewWS;" );
						IOUtils.AddFunctionLine( ref viewBody, "#endif" );
						IOUtils.CloseFunctionBody( ref viewBody );

						viewDirWS = "pomViewWorld" + OutputId;
						dataCollector.AddLocalVariable( UniqueId, CurrentPrecisionType, WirePortDataType.FLOAT3, viewDirWS,
							dataCollector.AddFunctions( "POMViewDirWorld( {0}, {1} )", viewBody, positionWS, camViewWS ) );

						if ( meshTangentView )
						{
							// Camera tangent view dir is kept for non-shadow passes (forward depth) so their result
							// is byte-for-byte unchanged; the shadow caster rebuilds it from the light direction.
							string worldToTangent = dataCollector.TemplateDataCollectorInstance.GetWorldToTangentMatrix( CurrentPrecisionType );
							string tanBody = string.Empty;
							IOUtils.AddFunctionHeader( ref tanBody, "inline float3 POMViewDirTangent( float3 cameraViewTS, float3 viewDirWS, float3x3 worldToTangent )" );
							IOUtils.AddFunctionLine( ref tanBody, "#if ( SHADERPASS == SHADERPASS_SHADOWCASTER )" );
							IOUtils.AddFunctionLine( ref tanBody, "return mul( worldToTangent, viewDirWS );" );
							IOUtils.AddFunctionLine( ref tanBody, "#else" );
							IOUtils.AddFunctionLine( ref tanBody, "return cameraViewTS;" );
							IOUtils.AddFunctionLine( ref tanBody, "#endif" );
							IOUtils.CloseFunctionBody( ref tanBody );

							viewDirTS = "pomViewTan" + OutputId;
							dataCollector.AddLocalVariable( UniqueId, CurrentPrecisionType, WirePortDataType.FLOAT3, viewDirTS,
								dataCollector.AddFunctions( "POMViewDirTangent( {0}, {1}, {2} )", tanBody, camViewTS, viewDirWS, worldToTangent ) );
						}
					}
					else if ( isHDRP )
					{
						// HDRP renders shadows in camera-relative space anchored to the MAIN camera, so GetViewDir
						// still points at the camera, not the light. The shadow view lives in UNITY_MATRIX_V, so
						// march along it: an orthographic shadow projection (directional light) uses the parallel
						// view forward, a perspective one (punctual) uses the direction to the shadow-view origin
						// from the inverse view matrix. Pass selected by the preprocessor.
						string viewBody = string.Empty;
						IOUtils.AddFunctionHeader( ref viewBody, "inline float3 POMViewDirWorld( float3 positionRWS, float3 cameraViewWS )" );
						IOUtils.AddFunctionLine( ref viewBody, "#if ( SHADERPASS == SHADERPASS_SHADOWS )" );
						IOUtils.AddFunctionLine( ref viewBody, "if ( UNITY_MATRIX_P._m33 > 0.5 )" );
						IOUtils.AddFunctionLine( ref viewBody, "return UNITY_MATRIX_V[ 2 ].xyz;" );
						IOUtils.AddFunctionLine( ref viewBody, "return normalize( UNITY_MATRIX_I_V._m03_m13_m23 - positionRWS );" );
						IOUtils.AddFunctionLine( ref viewBody, "#else" );
						IOUtils.AddFunctionLine( ref viewBody, "return cameraViewWS;" );
						IOUtils.AddFunctionLine( ref viewBody, "#endif" );
						IOUtils.CloseFunctionBody( ref viewBody );

						viewDirWS = "pomViewWorld" + OutputId;
						dataCollector.AddLocalVariable( UniqueId, CurrentPrecisionType, WirePortDataType.FLOAT3, viewDirWS,
							dataCollector.AddFunctions( "POMViewDirWorld( {0}, {1} )", viewBody, positionWS, camViewWS ) );

						if ( meshTangentView )
						{
							string worldToTangent = dataCollector.TemplateDataCollectorInstance.GetWorldToTangentMatrix( CurrentPrecisionType );
							string tanBody = string.Empty;
							IOUtils.AddFunctionHeader( ref tanBody, "inline float3 POMViewDirTangent( float3 cameraViewTS, float3 viewDirWS, float3x3 worldToTangent )" );
							IOUtils.AddFunctionLine( ref tanBody, "#if ( SHADERPASS == SHADERPASS_SHADOWS )" );
							IOUtils.AddFunctionLine( ref tanBody, "return mul( worldToTangent, viewDirWS );" );
							IOUtils.AddFunctionLine( ref tanBody, "#else" );
							IOUtils.AddFunctionLine( ref tanBody, "return cameraViewTS;" );
							IOUtils.AddFunctionLine( ref tanBody, "#endif" );
							IOUtils.CloseFunctionBody( ref tanBody );

							viewDirTS = "pomViewTan" + OutputId;
							dataCollector.AddLocalVariable( UniqueId, CurrentPrecisionType, WirePortDataType.FLOAT3, viewDirTS,
								dataCollector.AddFunctions( "POMViewDirTangent( {0}, {1}, {2} )", tanBody, camViewTS, viewDirWS, worldToTangent ) );
						}
					}
					else
					{
						viewDirWS = camViewWS;
						viewDirTS = camViewTS;
					}
				}
				else
				{
					// For correct shadows the parallax must march along the LIGHT in the shadow caster
					// pass (only UNITY_MATRIX_VP is rebound to the light there, not the view matrix).
					// Source the per-pass eye direction directly: light direction while casting shadows,
					// camera view direction otherwise.
					string viewBody = string.Empty;
					IOUtils.AddFunctionHeader( ref viewBody, "inline float3 POMViewDirWorld( float3 positionWS )" );
					IOUtils.AddFunctionLine( ref viewBody, "#if defined( UNITY_PASS_SHADOWCASTER )" );
					IOUtils.AddFunctionLine( ref viewBody, "if ( unity_LightShadowBias.x != 0.0 )" );
					IOUtils.AddFunctionLine( ref viewBody, "return normalize( UnityWorldSpaceLightDir( positionWS ) );" );
					IOUtils.AddFunctionLine( ref viewBody, "#endif" );
					IOUtils.AddFunctionLine( ref viewBody, "return normalize( UnityWorldSpaceViewDir( positionWS ) );" );
					IOUtils.CloseFunctionBody( ref viewBody );
					string viewCall = dataCollector.AddFunctions( "POMViewDirWorld( {0} )", viewBody, positionWS );

					viewDirWS = "pomViewWorld" + OutputId;
					dataCollector.AddLocalVariable( UniqueId, CurrentPrecisionType, WirePortDataType.FLOAT3, viewDirWS, viewCall );

					if ( meshTangentView )
					{
						string worldToTangent = GeneratorUtils.GenerateWorldToTangentMatrix( ref dataCollector, UniqueId, CurrentPrecisionType );
						viewDirTS = "pomViewTan" + OutputId;
						dataCollector.AddLocalVariable( UniqueId, CurrentPrecisionType, WirePortDataType.FLOAT3, viewDirTS,
							"mul( " + worldToTangent + ", " + viewDirWS + " )" );
					}
				}
			}
			else
			{
				dataCollector.ForceNormal = true;

				if ( dataCollector.IsTemplate )
				{
					viewDirWS = dataCollector.TemplateDataCollectorInstance.GetViewDir( CurrentPrecisionType, space: ViewSpace.World );
					if ( meshTangentView )
					{
						viewDirTS = dataCollector.TemplateDataCollectorInstance.GetViewDir( CurrentPrecisionType, space: ViewSpace.Tangent );
					}
				}
				else
				{
					viewDirWS = GeneratorUtils.GenerateViewDirection( ref dataCollector, UniqueId, space: ViewSpace.World );
					if ( meshTangentView )
					{
						viewDirTS = GeneratorUtils.GenerateViewDirection( ref dataCollector, UniqueId, space: ViewSpace.Tangent );
					}
				}
			}

			// min/max samples
			string minSamples = m_minSamplesPort.IsConnected ? m_minSamplesPort.GeneratePortInstructions( ref dataCollector ) : m_inlineMinSamples.GetValueOrProperty( false );
			string maxSamples = m_maxSamplesPort.IsConnected ? m_maxSamplesPort.GeneratePortInstructions( ref dataCollector ) : m_inlineMaxSamples.GetValueOrProperty( false );
			string sidewallSteps = m_sidewallStepsPort.IsConnected ? m_sidewallStepsPort.GeneratePortInstructions( ref dataCollector ) : m_sidewallSteps.ToString();

			//generate world normal
			string normalWS = string.Empty;
			bool terrainMeshNormal = m_tangentBasis == POMTangentBasis.Terrain && !m_terrainNormalPort.IsConnected;
			bool planarCustom = mapping == POMMapping.TriplanarCustom;
			bool planarWorld = planar && !planarCustom && m_planarSpace == POMPlanarSpace.World;
			if ( planar ? ( planarWorld || depthUsed ) : ( !customBasis || depthUsed || terrainMeshNormal ) )
			{
				if ( dataCollector.IsTemplate )
				{
					normalWS = dataCollector.TemplateDataCollectorInstance.GetWorldNormal( CurrentPrecisionType );
				}
				else
				{
					dataCollector.AddToInput( UniqueId, SurfaceInputs.WORLD_NORMAL, UIUtils.CurrentWindow.CurrentGraph.CurrentPrecision );
					dataCollector.AddToInput( UniqueId, SurfaceInputs.INTERNALDATA, addSemiColon: false );
					normalWS = GeneratorUtils.GenerateWorldNormal( ref dataCollector, UniqueId );
				}
			}

			string marchNormalWS = normalWS;
			if ( customBasis )
			{
				string basis = string.Empty;
				if ( m_tangentBasis == POMTangentBasis.Custom )
				{
					basis = m_worldToTangentPort.GeneratePortInstructions( ref dataCollector );
				}
				else
				{
					// @diogo: Unity terrain derives its tangent as cross( N, +Z ) with a negative sign
					string terrainNormal = "pomTerrainNormal" + OutputId;
					dataCollector.AddLocalVariable( UniqueId, CurrentPrecisionType, WirePortDataType.FLOAT3, terrainNormal, "normalize( " + ( terrainMeshNormal ? normalWS : m_terrainNormalPort.GeneratePortInstructions( ref dataCollector ) ) + " )" );
					string terrainTangent = "pomTerrainTangent" + OutputId;
					dataCollector.AddLocalVariable( UniqueId, CurrentPrecisionType, WirePortDataType.FLOAT3, terrainTangent, "normalize( cross( " + terrainNormal + ", float3( 0, 0, 1 ) ) )" );

					// @diogo: bent towards the eye so the view Z the march divides by never drops below
					// 1 / maxSamples, which caps the UV stride of a step at one scale
					string terrainMarchNormal = "pomTerrainMarchNormal" + OutputId;
					dataCollector.AddLocalVariable( UniqueId, CurrentPrecisionType, WirePortDataType.FLOAT3, terrainMarchNormal, terrainNormal + " + max( 1.0 / " + maxSamples + " - dot( " + terrainNormal + ", " + viewDirWS + " ), 0 ) * " + viewDirWS );
					basis = "float3x3( " + terrainTangent + ", -cross( " + terrainNormal + ", " + terrainTangent + " ), " + terrainMarchNormal + " )";
				}

				string worldToTangentBasis = "pomWorldToTangent" + OutputId;
				dataCollector.AddLocalVariable( UniqueId, CurrentPrecisionType, WirePortDataType.FLOAT3x3, worldToTangentBasis, basis );
				viewDirTS = "pomViewTan" + OutputId;
				dataCollector.AddLocalVariable( UniqueId, CurrentPrecisionType, WirePortDataType.FLOAT3, viewDirTS, "mul( " + worldToTangentBasis + ", " + viewDirWS + " )" );
				marchNormalWS = worldToTangentBasis + "[ 2 ]";
			}

			string planarNormal = string.Empty;
			string planarView = string.Empty;
			string[] planarProjections = null;
			string planarWeights = string.Empty;
			string planarSlots = string.Empty;
			if ( planar )
			{
				textcoords = GeneratePlanarSetup( ref dataCollector, UniqueId, CurrentPrecisionType, "pom", OutputId, mapping, m_planarProjection, m_planarSpace, m_planarInputPorts, m_stochasticInputPorts[ 3 ], m_tilingPort, m_defaultTiling, m_falloffPort, m_defaultFalloff, m_skipLowWeights, normalWS, viewDirWS,
					out planarNormal, out planarView, out planarProjections, out planarWeights, out planarSlots );
			}

			string dx = "ddx( " + textcoords + " )";
			string dy = "ddy( " + textcoords + " )";
			dataCollector.NotifyDivergenceHazard( UniqueId );

			string refPlane = m_defaultRefPlane.ToString();
			if ( m_refPlanePort.IsConnected )
				refPlane = m_refPlanePort.GeneratePortInstructions( ref dataCollector );


			string curvature = "float2( "+ m_CurvatureVector.x + ", " + m_CurvatureVector.y + " )";
			if ( useCurvature )
			{
				if ( curvatureBias )
				{
					dataCollector.AddToProperties( UniqueId, "[Header( Parallax Occlusion Mapping )]", 300 );
					dataCollector.AddToProperties( UniqueId, "_CurvFix(\"Curvature Bias\", Range( 0, 1 ) ) = 1", 301 );
					dataCollector.AddToUniforms( UniqueId, "float _CurvFix;", true );
				}

				if ( m_curvaturePort.IsConnected )
					curvature = m_curvaturePort.GeneratePortInstructions( ref dataCollector );
			}


			string localVarName = "OffsetPOM" + OutputId;
			//string textureSTType = dataCollector.IsSRP ? "float4 " : "uniform float4 ";
			//dataCollector.AddToUniforms( UniqueId, textureSTType + texture +"_ST;");
			var textureProperty = m_texPort.GetOutputNodeWhichIsNotRelay( 0 ) as TexturePropertyNode;

			// @diogo: only Clip Edges reads the tiling arg; skip _ST otherwise, it may not exist (Fetch mode)
			string tiling = "float2( 1, 1 )";
			if ( clipEdges )
			{
				tiling = GenerateTextureVector( ref m_texCoordsHelper, ref dataCollector, textureProperty, texture + "_ST" ) + ".xy";
			}

			string texelSize = string.Empty;
			if ( method == POMMethod.Hierarchical )
			{
				texelSize = GenerateTextureVector( ref m_texelSizeHelper, ref dataCollector, textureProperty, texture + "_TexelSize" );
			}
			//////

			string textureArgs = string.Empty;
			if( !legacySampler && ( outsideGraph.SamplingMacros || m_texPort.DataType == WirePortDataType.SAMPLER2DARRAY ) )
			{
				string sampler = string.Empty;
				if( m_ssPort.IsConnected )
				{
					sampler = m_ssPort.GeneratePortInstructions( ref dataCollector );
				}
				else
				{
					sampler = GeneratorUtils.GenerateSamplerState( ref dataCollector, UniqueId, texture, ( textureProperty != null ) ? textureProperty.CurrentVariableMode : VariableMode.Create );
				}
				if( outsideGraph.IsSRP )
				{
					textureArgs = texture + ", " + sampler;
				}
				else
				{
					textureArgs = texture + ", " + sampler;
				}
			}
			else
			{
				if ( m_ssPort.IsConnected )
				{
					dataCollector.ShowPassWarning( UniqueId, SamplerStateNode.MessageCustomSamplerIgnored );
				}
				textureArgs = texture;
			}
			//string functionResult = dataCollector.AddFunctions( m_functionHeader, m_functionBody, ( (m_pomTexType == POMTexTypes.TextureArray) ? "UNITY_PASS_TEX2DARRAY(" + texture + ")": texture), textcoords, dx, dy, normalWorld, worldViewDir, viewDirTan, m_minSamples, m_maxSamples, scale, refPlane, texture+"_ST.xy", curvature, arrayIndex );
			dataCollector.AddStruct( UniqueId, PomSettingsType, PomSettingsDeclaration );
			string settingsVar = "pomSettings" + OutputId;
			dataCollector.AddLocalVariable( UniqueId, PomSettingsType + " " + settingsVar + " = ( " + PomSettingsType + " )0;" );
			dataCollector.AddLocalVariable( UniqueId, settingsVar + ".minSamples = " + minSamples + ";" );
			dataCollector.AddLocalVariable( UniqueId, settingsVar + ".maxSamples = " + maxSamples + ";" );
			string stepCount = string.Empty;
			if ( m_stepCount == POMStepCount.ScreenSpace )
			{
				// @diogo: both bounds take the count, so every march's view-angle blend returns it unchanged
				string rayPixels = "pomRayPixels" + OutputId;
				string rayPixelsCall = planar ? AddPlanarRayPixelsFunction( ref dataCollector, planarNormal, planarView, scale, dx, dy ) :
					AddRayPixelsFunction( ref dataCollector, viewDirTS, scale, ( m_texPort.DataType == WirePortDataType.SAMPLER3D ) ? dx + ".xy" : dx, ( m_texPort.DataType == WirePortDataType.SAMPLER3D ) ? dy + ".xy" : dy );
				dataCollector.AddLocalVariable( UniqueId, PrecisionType.Float, WirePortDataType.FLOAT, rayPixels, rayPixelsCall );
				stepCount = "pomStepCount" + OutputId;
				dataCollector.AddLocalVariable( UniqueId, "int " + stepCount + " = ( int )clamp( ceil( " + rayPixels + " * " + m_stepsPerPixel + " ), ( float )" + minSamples + ", ( float )" + maxSamples + " );" );
				dataCollector.AddLocalVariable( UniqueId, settingsVar + ".minSamples = " + stepCount + ";" );
				dataCollector.AddLocalVariable( UniqueId, settingsVar + ".maxSamples = " + stepCount + ";" );
			}
			dataCollector.AddLocalVariable( UniqueId, settingsVar + ".sidewallSteps = " + sidewallSteps + ";" );
			dataCollector.AddLocalVariable( UniqueId, settingsVar + ".parallax = " + scale + ";" );
			dataCollector.AddLocalVariable( UniqueId, settingsVar + ".refPlane = " + refPlane + ";" );
			dataCollector.AddLocalVariable( UniqueId, settingsVar + ".tiling = " + tiling + ";" );
			dataCollector.AddLocalVariable( UniqueId, settingsVar + ".curvature = " + curvature + ";" );
			dataCollector.AddLocalVariable( UniqueId, settingsVar + ".curvatureBias = " + ( curvatureBias ? "_CurvFix" : "0" ) + ";" );
			dataCollector.AddLocalVariable( UniqueId, settingsVar + ".stochasticContrast = " + ( mapping == POMMapping.Stochastic ? m_stochasticContrast.ToString() : "0" ) + ";" );
			dataCollector.AddLocalVariable( UniqueId, settingsVar + ".heightMask = " + ChannelMask( m_selectedChannelInt ) + ";" );
			dataCollector.AddLocalVariable( UniqueId, settingsVar + ".invertHeight = " + ( m_invertHeight ? "true" : "false" ) + ";" );
			dataCollector.AddLocalVariable( UniqueId, settingsVar + ".useCurvature = " + ( useCurvature ? "true" : "false" ) + ";" );
			dataCollector.AddLocalVariable( UniqueId, settingsVar + ".clipEdges = " + ( clipEdges ? "true" : "false" ) + ";" );
			// @diogo: the cone mask and texel size follow the settings, so POMSettings stays as Layered declares it
			string settingsArgs = settingsVar + ( ( method == POMMethod.RelaxedCone ) ? ", " + ChannelMask( m_coneChannelInt ) : ( method == POMMethod.Hierarchical ) ? ", " + texelSize : string.Empty );
			string[] stochasticInputs = new string[ m_stochasticInputPorts.Length ];
			string functionResult = string.Empty;
			if ( planar )
			{
				functionResult = dataCollector.AddFunctions( m_functionName + PomFunctionArgs, m_functionBody, textureArgs, textcoords, dx, dy, planarNormal, planarView, planarSlots, arrayIndex, settingsArgs );
			}
			else if ( mapping == POMMapping.StochasticCustom )
			{
				for ( int i = 0; i < stochasticInputs.Length; i++ )
				{
					stochasticInputs[ i ] = m_stochasticInputPorts[ i ].GeneratePortInstructions( ref dataCollector );
				}
				functionResult = dataCollector.AddFunctions( m_functionName + PomCustomFunctionArgs, m_functionBody, textureArgs, textcoords, dx, dy, marchNormalWS, viewDirWS, viewDirTS, arrayIndex, settingsArgs,
					"( " + stochasticInputs[ 0 ] + " - " + textcoords + " )", "( " + stochasticInputs[ 1 ] + " - " + textcoords + " )", "( " + stochasticInputs[ 2 ] + " - " + textcoords + " )", stochasticInputs[ 3 ] );
			}
			else
			{
				functionResult = dataCollector.AddFunctions( m_functionName + PomFunctionArgs, m_functionBody, textureArgs, textcoords, dx, dy, marchNormalWS, viewDirWS, viewDirTS, arrayIndex, settingsArgs );
			}

			dataCollector.AddLocalVariable( UniqueId, CurrentPrecisionType, planar ? WirePortDataType.FLOAT4 : WirePortDataType.FLOAT3, localVarName, functionResult );
			m_outputPorts[ 0 ].SetLocalValue( localVarName + ".xy", dataCollector.PortCategory );

			OutputPort mappingPort = m_outputPorts[ MappingOutput ];
			if ( outputId == MappingOutput || mappingPort.IsConnected )
			{
				GenerateMappingStruct( ref dataCollector, UniqueId, CurrentPrecisionType, m_nodeAttribs.Name, mappingPort, m_mapping, mapping, m_planarProjection, MappingDefinition( m_mappingStructs, m_mapping ), "pomMapping" + OutputId,
					localVarName, settingsVar, stochasticInputs, textcoords, planarProjections, planarWeights, planarNormal, m_planarSpace );
			}

			if ( depthUsed )
			{
				// Device depth (clipPos.z/clipPos.w) of the parallax-displaced surface point.
				// The hit lies along the (pass-correct) view ray, pushed into the surface by the parallax
				// height. The tangent-space height is converted to world units automatically from the
				// screen-space derivatives of the world position (auto via worldPos derivatives).
				string worldPerUV = "pomWorldPerUV" + OutputId;
				if ( planar )
				{
					// @diogo: world units per projection unit, so the march's projection-space height converts
					// the same way the UV march's does
					string worldPerUnit = planarWorld ? "1" : "length( ddx( " + positionWS + " ) + ddy( " + positionWS + " ) ) / max( length( " + dx + " + " + dy + " ), 1e-5 )";
					dataCollector.AddLocalVariable( UniqueId, CurrentPrecisionType, WirePortDataType.FLOAT, worldPerUV, worldPerUnit );
				}
				else
				{
					string uvForDepth = "( " + textcoords + " ).xy";
					dataCollector.AddLocalVariable( UniqueId, CurrentPrecisionType, WirePortDataType.FLOAT, worldPerUV,
						"length( ddx( " + positionWS + " ) + ddy( " + positionWS + " ) ) / max( length( ddx( " + uvForDepth + " ) + ddy( " + uvForDepth + " ) ), 1e-5 )" );
				}

				// @diogo: the march starts refPlane heights above the geometry, so the surface sits at depth
				// fraction refPlane; hits above it are raised ( negative push ), hits below are pushed in
				string depthFromSurface = localVarName + ( planar ? ".w" : ".z" );
				if ( m_refPlanePort.IsConnected || m_defaultRefPlane != 0 )
				{
					depthFromSurface = "( " + depthFromSurface + " - " + refPlane + " )";
				}
				string worldHeight = "pomWorldHeight" + OutputId;
				dataCollector.AddLocalVariable( UniqueId, CurrentPrecisionType, WirePortDataType.FLOAT, worldHeight,
					depthFromSurface + " * " + scale + " * " + worldPerUV );

				// worldViewDir is the current pass's eye direction (camera or light), so the displacement
				// and the clip-space projection below stay consistent and shadows do not swim with the camera.
				string ndotv = "pomNdotV" + OutputId;
				dataCollector.AddLocalVariable( UniqueId, CurrentPrecisionType, WirePortDataType.FLOAT, ndotv,
					"dot( " + viewDirWS + ", " + marchNormalWS + " )" );

				{
					// POM self-shadow acne fix. The shadow caster marches the height field along the
					// light while the receiver marches along the camera, so the two displaced surfaces disagree
					// by about one marching layer - a fixed WORLD-space gap. The light's normal bias ( receiver ) and
					// depth bias ( caster ) both scale with the shadow texel size, so they shrink to
					// nothing at high shadow resolution and the gap shows up as acne. Push the caster hit half a
					// layer further from the light ( resolution-independent ) so the receiver's own surface stays
					// in front of the stored depth. Lower the 0.5 factor if it ever reads as peter-panning.

					// @diogo: all pipelines, the gap grows with scale * world size per UV ( one texture over a
					// whole terrain ); Built-In's camera depth pass also runs the shadow caster, with a zero bias
					string shadowPassGate = isHDRP ? "#if ( SHADERPASS == SHADERPASS_SHADOWS )" : ( isURP ? "#if ( SHADERPASS == SHADERPASS_SHADOWCASTER )" : "#if defined( UNITY_PASS_SHADOWCASTER )" );
					string shadowPush = dataCollector.IsSRP ? "0.5" : "( unity_LightShadowBias.x != 0.0 ? 0.5 : 0.0 )";
					string shadowSteps = "pomShadowSteps" + OutputId;
					dataCollector.AddLocalVariable( UniqueId, shadowPassGate, true );
					string shadowStepsValue = ( m_stepCount == POMStepCount.ScreenSpace ) ? "( float )" + stepCount : "floor( lerp( (float)" + maxSamples + ", (float)" + minSamples + ", saturate( " + ndotv + " ) ) )";
					dataCollector.AddLocalVariable( UniqueId, "float " + shadowSteps + " = " + shadowStepsValue + ";" );
					dataCollector.AddLocalVariable( UniqueId, worldHeight + " += " + shadowPush + " * " + scale + " * " + worldPerUV + " / max( " + shadowSteps + ", 1.0 );" );
					dataCollector.AddLocalVariable( UniqueId, "#endif", true );
				}

				// At grazing eye/light angles the 1/cos term explodes and the hit shoots sideways ( the old
				// max() clamped the denominator, keeping it huge instead of bounded ). Zero the displacement
				// past the horizon so the shadow stops drifting along the light.
				string rayDist = "pomRayDist" + OutputId;
				dataCollector.AddLocalVariable( UniqueId, CurrentPrecisionType, WirePortDataType.FLOAT, rayDist,
					"( " + ndotv + " > 1e-6 ) ? ( " + worldHeight + " / " + ndotv + " ) : 0" );

				string basePos = positionWS;
				if ( !dataCollector.IsSRP )
				{
					// Writing device depth in the shadow caster replaces the rasterized depth, so the vertex
					// normal-offset shadow bias is lost. Re-apply it here, scaled by the sine between normal
					// and light so it vanishes head-on and peaks at grazing ( Witness normal-offset technique ).
					string biasBody = string.Empty;
					IOUtils.AddFunctionHeader( ref biasBody, "inline float3 POMShadowBiasPos( float3 positionWS, float3 normalWS, float3 lightWS )" );
					IOUtils.AddFunctionLine( ref biasBody, "#if defined( UNITY_PASS_SHADOWCASTER )" );
					// @diogo: .z is the normal offset in world units, as in UnityClipSpaceShadowCasterPos;
					// .x is the clip-space depth bias and is next to nothing as a world offset
					IOUtils.AddFunctionLine( ref biasBody, "if ( unity_LightShadowBias.z != 0.0 )" );
					IOUtils.AddFunctionLine( ref biasBody, "{" );
					IOUtils.AddFunctionLine( ref biasBody, "float shadowCos = dot( normalWS, lightWS );" );
					IOUtils.AddFunctionLine( ref biasBody, "float shadowSine = sqrt( saturate( 1.0 - shadowCos * shadowCos ) );" );
					IOUtils.AddFunctionLine( ref biasBody, "positionWS -= normalWS * shadowSine * unity_LightShadowBias.z;" );
					IOUtils.AddFunctionLine( ref biasBody, "}" );
					IOUtils.AddFunctionLine( ref biasBody, "#endif" );
					IOUtils.AddFunctionLine( ref biasBody, "return positionWS;" );
					IOUtils.CloseFunctionBody( ref biasBody );
					basePos = "pomBiasedPos" + OutputId;
					dataCollector.AddLocalVariable( UniqueId, CurrentPrecisionType, WirePortDataType.FLOAT3, basePos,
						dataCollector.AddFunctions( "POMShadowBiasPos( {0}, {1}, {2} )", biasBody, positionWS, normalWS, viewDirWS ) );
				}
				// @diogo: kept in a local, the template rebuilds its own position from the Depth port
				string hitPos = "pomHitPos" + OutputId;
				dataCollector.AddLocalVariable( UniqueId, CurrentPrecisionType, WirePortDataType.FLOAT3, hitPos, basePos + " - " + viewDirWS + " * " + rayDist );

				string clipExpr;
				if ( isURP )
				{
					// Writing device depth replaces the rasterized depth, which in the shadow caster was
					// biased in the vertex via ApplyShadowBias + the near-clip clamp. Re-apply both to the
					// displaced point so the depth lines up with the rest of the geometry's shadow map.
					string shadowClipBody = string.Empty;
					IOUtils.AddFunctionHeader( ref shadowClipBody, "inline float4 POMClipPos( float3 positionWS, float3 normalWS, float3 lightDir )" );
					IOUtils.AddFunctionLine( ref shadowClipBody, "#if ( SHADERPASS == SHADERPASS_SHADOWCASTER )" );
					IOUtils.AddFunctionLine( ref shadowClipBody, "float4 positionCS = TransformWorldToHClip( ApplyShadowBias( positionWS, normalWS, lightDir ) );" );
					IOUtils.AddFunctionLine( ref shadowClipBody, "#if UNITY_REVERSED_Z" );
					IOUtils.AddFunctionLine( ref shadowClipBody, "positionCS.z = min( positionCS.z, UNITY_NEAR_CLIP_VALUE );" );
					IOUtils.AddFunctionLine( ref shadowClipBody, "#else" );
					IOUtils.AddFunctionLine( ref shadowClipBody, "positionCS.z = max( positionCS.z, UNITY_NEAR_CLIP_VALUE );" );
					IOUtils.AddFunctionLine( ref shadowClipBody, "#endif" );
					IOUtils.AddFunctionLine( ref shadowClipBody, "return positionCS;" );
					IOUtils.AddFunctionLine( ref shadowClipBody, "#else" );
					IOUtils.AddFunctionLine( ref shadowClipBody, "return TransformWorldToHClip( positionWS );" );
					IOUtils.AddFunctionLine( ref shadowClipBody, "#endif" );
					IOUtils.CloseFunctionBody( ref shadowClipBody );
					clipExpr = dataCollector.AddFunctions( "POMClipPos( {0}, {1}, {2} )", shadowClipBody, hitPos, normalWS, viewDirWS );
				}
				else if ( isHDRP )
				{
					clipExpr = "TransformWorldToHClip( " + hitPos + " )";
				}
				else
				{
					// UnityWorldToClipPos is the light's VP in the shadow caster pass; apply the same linear
					// shadow bias the geometry uses so the displaced depth lines up with the shadow map.
					string clipBody = string.Empty;
					IOUtils.AddFunctionHeader( ref clipBody, "inline float4 POMClipPos( float3 positionWS )" );
					IOUtils.AddFunctionLine( ref clipBody, "float4 positionCS = UnityWorldToClipPos( positionWS );" );
					IOUtils.AddFunctionLine( ref clipBody, "#if defined( UNITY_PASS_SHADOWCASTER )" );
					IOUtils.AddFunctionLine( ref clipBody, "positionCS = UnityApplyLinearShadowBias( positionCS );" );
					IOUtils.AddFunctionLine( ref clipBody, "#endif" );
					IOUtils.AddFunctionLine( ref clipBody, "return positionCS;" );
					IOUtils.CloseFunctionBody( ref clipBody );
					clipExpr = dataCollector.AddFunctions( "POMClipPos( {0} )", clipBody, hitPos );
				}
				dataCollector.AddLocalVariable( UniqueId, CurrentPrecisionType, WirePortDataType.FLOAT4, positionCS, clipExpr );

				string deviceDepth = "pomDeviceDepth" + OutputId;
				dataCollector.AddLocalVariable( UniqueId, CurrentPrecisionType, WirePortDataType.FLOAT, deviceDepth,
					positionCS + ".z / " + positionCS + ".w" );

				if ( !isHDRP )
				{
					// @diogo: OpenGL-like clip space spans -1..1 in Z, while the written depth spans 0..1
					dataCollector.AddLocalVariable( UniqueId, isURP ? "#if !UNITY_REVERSED_Z" : "#if !defined( UNITY_REVERSED_Z )", true );
					dataCollector.AddLocalVariable( UniqueId, deviceDepth + " = ( " + deviceDepth + " - UNITY_NEAR_CLIP_VALUE ) / ( 1.0 - UNITY_NEAR_CLIP_VALUE );" );
					dataCollector.AddLocalVariable( UniqueId, "#endif", true );
				}

				if ( isHDRP )
				{
					// HDRP applies the shadow slope-scale depth bias through the rasterizer ( SetGlobalDepthBias ),
					// which is bypassed when the fragment writes SV_Depth manually, so the displaced depth lands
					// unbiased and self-shadows ( acne that grows with the shadow texel footprint as the camera
					// pulls back ). Re-apply it exactly as HDRP's own ShaderPassDepthOnly does under _DEPTHOFFSET_ON.
					dataCollector.AddLocalVariable( UniqueId, "#if ( SHADERPASS == SHADERPASS_SHADOWS )", true );
					dataCollector.AddLocalVariable( UniqueId, deviceDepth + " += max( abs( ddx( " + deviceDepth + " ) ), abs( ddy( " + deviceDepth + " ) ) ) * _SlopeScaleDepthBias;" );
					dataCollector.AddLocalVariable( UniqueId, "#endif", true );
				}

				m_outputPorts[ 1 ].SetLocalValue( deviceDepth, dataCollector.PortCategory );
			}

			return m_outputPorts[ outputId ].LocalValue( dataCollector.PortCategory );
		}

		private static string ChannelMask( int channel )
		{
			string[] mask = { "0", "0", "0", "0" };
			mask[ channel ] = "1";
			return "float4( " + string.Join( ", ", mask ) + " )";
		}

		// Declares the Tex texture's float4 uniform name, such as its _ST or _TexelSize, through helper, the way
		// the texture property itself is declared, and returns the name.
		private string GenerateTextureVector( ref Vector4Node helper, ref MasterNodeDataCollector dataCollector, TexturePropertyNode textureProperty, string name )
		{
			if ( helper == null )
			{
				helper = CreateInstance<Vector4Node>();
				helper.ContainerGraph = ContainerGraph;
				helper.SetBaseUniqueId( UniqueId, true );
				helper.RegisterPropertyOnInstancing = false;
			}

			helper.AddGlobalToSRPBatcher = ( textureProperty != null ) ? ( textureProperty.CurrentParameterType != PropertyType.Global ) : true;
			helper.CurrentParameterType = PropertyType.Global;
			helper.SetRawVariableMode( ( textureProperty != null ) ? textureProperty.CurrentVariableMode : VariableMode.Create );

			helper.ResetOutputLocals();
			helper.SetRawPropertyName( name );
			return helper.GenerateShaderForOutput( 0, ref dataCollector, false );
		}

		// Adds the helper giving the screen pixels the full-depth UV ray crosses, mapped through the inverse of the
		// UV Jacobian [ dx dy ], or 1e30 for a degenerate Jacobian so the count clamps to Max; returns its call.
		private static string AddRayPixelsFunction( ref MasterNodeDataCollector dataCollector, string viewDirTan, string parallax, string dx, string dy )
		{
			string body = string.Empty;
			IOUtils.AddFunctionHeader( ref body, "inline float POMRayPixels( float3 viewDirTan, float parallax, float2 dx, float2 dy )" );
			IOUtils.AddFunctionLine( ref body, "float2 plane = parallax * ( viewDirTan.xy / ( ( abs( viewDirTan.z ) > 1e-5 ) ? viewDirTan.z : 1e-5 ) );" );
			IOUtils.AddFunctionLine( ref body, "float det = dx.x * dy.y - dy.x * dx.y;" );
			IOUtils.AddFunctionLine( ref body, "float pixels = 1e30;" );
			IOUtils.AddFunctionLine( ref body, "if ( abs( det ) >= 1e-12 )" );
			IOUtils.AddFunctionLine( ref body, "{" );
			IOUtils.AddFunctionLine( ref body, " \tfloat2 screen = float2( dy.y * plane.x - dy.x * plane.y, dx.x * plane.y - dx.y * plane.x ) / det;" );
			IOUtils.AddFunctionLine( ref body, " \tpixels = length( screen );" );
			IOUtils.AddFunctionLine( ref body, "}" );
			IOUtils.AddFunctionLine( ref body, "return pixels;" );
			IOUtils.CloseFunctionBody( ref body );
			dataCollector.AddFunction( "POMRayPixels", body );
			return "POMRayPixels( " + viewDirTan + ", " + parallax + ", " + dx + ", " + dy + " )";
		}

		// Adds the planar helper: the full-depth projection-space ray's part along the surface, solved in the span
		// of the position derivatives by least squares, or 1e30 when they are degenerate; returns its call.
		private static string AddPlanarRayPixelsFunction( ref MasterNodeDataCollector dataCollector, string normal, string viewDir, string parallax, string dPdx, string dPdy )
		{
			string body = string.Empty;
			IOUtils.AddFunctionHeader( ref body, "inline float POMPlanarRayPixels( float3 normal, float3 viewDir, float parallax, float3 dPdx, float3 dPdy )" );
			IOUtils.AddFunctionLine( ref body, "float viewDotNormal = dot( viewDir, normal );" );
			IOUtils.AddFunctionLine( ref body, "float3 plane = parallax * viewDir / ( ( abs( viewDotNormal ) > 1e-5 ) ? viewDotNormal : 1e-5 );" );
			IOUtils.AddFunctionLine( ref body, "float3 tangential = plane - normal * dot( plane, normal );" );
			IOUtils.AddFunctionLine( ref body, "float a = dot( dPdx, dPdx );" );
			IOUtils.AddFunctionLine( ref body, "float b = dot( dPdx, dPdy );" );
			IOUtils.AddFunctionLine( ref body, "float c = dot( dPdy, dPdy );" );
			IOUtils.AddFunctionLine( ref body, "float det = a * c - b * b;" );
			IOUtils.AddFunctionLine( ref body, "float pixels = 1e30;" );
			// @diogo: relative, the derivatives' scale follows the projection space; fails for parallel or zero ones
			IOUtils.AddFunctionLine( ref body, "if ( det > 1e-6 * a * c )" );
			IOUtils.AddFunctionLine( ref body, "{" );
			IOUtils.AddFunctionLine( ref body, " \tfloat2 projected = float2( dot( dPdx, tangential ), dot( dPdy, tangential ) );" );
			IOUtils.AddFunctionLine( ref body, " \tfloat2 screen = float2( c * projected.x - b * projected.y, a * projected.y - b * projected.x ) / det;" );
			IOUtils.AddFunctionLine( ref body, " \tpixels = length( screen );" );
			IOUtils.AddFunctionLine( ref body, "}" );
			IOUtils.AddFunctionLine( ref body, "return pixels;" );
			IOUtils.CloseFunctionBody( ref body );
			dataCollector.AddFunction( "POMPlanarRayPixels", body );
			return "POMPlanarRayPixels( " + normal + ", " + viewDir + ", " + parallax + ", " + dPdx + ", " + dPdy + " )";
		}

		private void GeneratePOMfunction( ref MasterNodeDataCollector dataCollector )
		{
			ParentGraph outsideGraph = UIUtils.CurrentWindow.OutsideGraph;
			// @diogo: a template-declared legacy sampler can only be sampled through the texXD intrinsics (#241)
			bool legacySampler = GeneratorUtils.IsLegacyTemplateSampler( m_texPort );
			m_functionBody = string.Empty;
			POMMapping mapping = Mapping;
			m_functionName = "POM" + ( m_texPort.DataType == WirePortDataType.SAMPLER3D ? "3D" : m_texPort.DataType == WirePortDataType.SAMPLER2DARRAY ? "Array" : string.Empty ) + ( mapping == POMMapping.Stochastic ? "Stochastic" : mapping == POMMapping.StochasticCustom ? "StochasticCustom" : string.Empty ) + ( m_useCurvature ? "Curvature" : string.Empty ) + ( legacySampler ? "Legacy" : string.Empty );
			bool stochastic = mapping == POMMapping.Stochastic || mapping == POMMapping.StochasticCustom;
			bool stochasticBuiltIn = mapping == POMMapping.Stochastic;
			string customParams = mapping == POMMapping.StochasticCustom ? PomCustomFunctionParams : string.Empty;
			if ( stochasticBuiltIn )
			{
				AddStochasticFunctions( ref dataCollector );
			}
			switch( m_texPort.DataType )
			{
				default:
				case WirePortDataType.SAMPLER2D:
				{
					string sampleParam = string.Empty;
					sampleParam = GeneratorUtils.GetPropertyDeclaraction( "heightMap", TextureType.Texture2D, ", ", legacySampler ) + GeneratorUtils.GetSamplerDeclaraction( "samplerheightMap", TextureType.Texture2D, ", ", legacySampler );
					IOUtils.AddFunctionHeader( ref m_functionBody, string.Format("inline float3 " + m_functionName + "( {0}float2 uvs, float2 dx, float2 dy, float3 normalWorld, float3 viewWorld, float3 viewDirTan, int index, POMSettings settings" + customParams + " )", sampleParam ));
				}
				break;
				case WirePortDataType.SAMPLER3D:
				{
					string sampleParam = string.Empty;
					sampleParam = GeneratorUtils.GetPropertyDeclaraction( "heightMap", TextureType.Texture3D, ", ", legacySampler ) + GeneratorUtils.GetSamplerDeclaraction( "samplerheightMap", TextureType.Texture3D, ", ", legacySampler );
					IOUtils.AddFunctionHeader( ref m_functionBody, string.Format( "inline float3 " + m_functionName + "( {0}float3 uvs, float3 dx, float3 dy, float3 normalWorld, float3 viewWorld, float3 viewDirTan, int index, POMSettings settings )", sampleParam ) );
				}
				break;
				case WirePortDataType.SAMPLER2DARRAY:
				if( outsideGraph.IsSRP )
					IOUtils.AddFunctionHeader( ref m_functionBody, "inline float3 " + m_functionName + "( TEXTURE2D_ARRAY(heightMap), SAMPLER(samplerheightMap), float2 uvs, float2 dx, float2 dy, float3 normalWorld, float3 viewWorld, float3 viewDirTan, int index, POMSettings settings" + customParams + " )" );
				else
					IOUtils.AddFunctionHeader( ref m_functionBody, "inline float3 " + m_functionName + "( UNITY_DECLARE_TEX2DARRAY_NOSAMPLER(heightMap), SamplerState samplerheightMap, float2 uvs, float2 dx, float2 dy, float3 normalWorld, float3 viewWorld, float3 viewDirTan, int index, POMSettings settings" + customParams + " )" );
				break;
			}

			IOUtils.AddFunctionLine( ref m_functionBody, "float3 result = 0;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float stepIndex = 0;" );
			//IOUtils.AddFunctionLine( ref m_functionBody, "float numSteps = ( float )( minSamples + dot( viewWorld, normalWorld ) * ( maxSamples - minSamples ) );" );
			//IOUtils.AddFunctionLine( ref m_functionBody, "float numSteps = ( float )lerp( maxSamples, minSamples, length( fwidth( uvs ) ) * 10 );" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float numSteps = floor( lerp( (float)settings.maxSamples, (float)settings.minSamples, saturate( dot( normalWorld, viewWorld ) ) ) );" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float layerHeight = 1.0 / numSteps;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float2 plane = settings.parallax * ( viewDirTan.xy / viewDirTan.z );" );
			IOUtils.AddFunctionLine( ref m_functionBody, "uvs.xy += settings.refPlane * plane;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float2 deltaTex = -plane * layerHeight;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float2 prevTexOffset = 0;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float prevRayZ = 1.0f;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float prevHeight = 0.0f;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float2 currTexOffset = deltaTex;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float currRayZ = 1.0f - layerHeight;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float currHeight = 0.0f;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float intersection = 0;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float2 finalTexOffset = 0;" );
			if ( stochasticBuiltIn )
			{
				IOUtils.AddFunctionLine( ref m_functionBody, "float2 stochasticOffset1, stochasticOffset2, stochasticOffset3;" );
				IOUtils.AddFunctionLine( ref m_functionBody, "float3 stochasticWeights;" );
			}
			IOUtils.AddFunctionLine( ref m_functionBody, "while ( stepIndex < numSteps + 1 )" );
			IOUtils.AddFunctionLine( ref m_functionBody, "{" );

			string textureProp = "heightMap";
			string sampleState = "samplerheightMap";

			string uvs = "uvs + currTexOffset";
			if( m_texPort.DataType == WirePortDataType.SAMPLER3D )
				uvs = "float3(uvs.xy + currTexOffset, uvs.z)";
			else if( m_texPort.DataType == WirePortDataType.SAMPLER2DARRAY )
				uvs = outsideGraph.IsSRP ? uvs + ", index" : "float3(" + uvs + ", index)";

			string samplingCall = GeneratorUtils.GenerateSamplingCall( ref dataCollector, m_texPort.DataType, textureProp, sampleState, uvs, legacySampler, MipType.Derivative, "dx", "dy" );
			if ( stochastic )
			{
				if ( stochasticBuiltIn )
				{
					IOUtils.AddFunctionLine( ref m_functionBody, " \tPOMStochasticLattice( uvs + currTexOffset, settings.stochasticContrast, false, stochasticOffset1, stochasticOffset2, stochasticOffset3, stochasticWeights );" );
				}
				IOUtils.AddFunctionLine( ref m_functionBody, " \tcurrHeight = dot( " + GenerateStochasticHeight( ref dataCollector, "currTexOffset", legacySampler ) + ", settings.heightMask );" );
			}
			else
			{
				IOUtils.AddFunctionLine( ref m_functionBody, " \tcurrHeight = dot( " + samplingCall + ", settings.heightMask );" );
			}
			IOUtils.AddFunctionLine( ref m_functionBody, " \tif ( settings.invertHeight ) currHeight = 1.0 - currHeight;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \tif ( settings.useCurvature )" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t{" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tresult.z = dot( settings.curvature, currTexOffset * currTexOffset );" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tcurrHeight *= 1 - result.z;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t}" );
			// The top of the ray ( rayZ 1, offset 0 ) is never sampled, so prevHeight/prevRayZ stay sentinels
			// ( 0, 1 ) until the first advance. A feature tall enough to hit on step 0 would interpolate against
			// that sentinel and collapse to a near-constant shallow depth - a flat shelf near the ref plane,
			// worst at near-perpendicular views/lights where coarse layers make most texels hit on step 0. Seed
			// the bracket with the entry sample so a step-0 hit resolves to the real surface height ( 1 - H ).
			IOUtils.AddFunctionLine( ref m_functionBody, " \tif ( stepIndex == 0 ) prevHeight = currHeight;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \tif ( currHeight > currRayZ )" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t{" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tstepIndex = numSteps + 1;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t}" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \telse" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t{" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tstepIndex++;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tprevTexOffset = currTexOffset;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tprevRayZ = currRayZ;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tprevHeight = currHeight;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tcurrTexOffset += deltaTex;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tcurrRayZ -= settings.useCurvature ? layerHeight * ( 1 - result.z ) * ( 1 + settings.curvatureBias ) : layerHeight;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t}" );
			IOUtils.AddFunctionLine( ref m_functionBody, "}" );

			// @diogo: seeds the result for a zero sidewallSteps; the guard keeps a constant 0 from
			// reaching the loop, which FXC warns about ("loop only executes for 0 iteration(s)")
			IOUtils.AddFunctionLine( ref m_functionBody, "finalTexOffset = currTexOffset;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "if ( settings.sidewallSteps > 0 )" );
			IOUtils.AddFunctionLine( ref m_functionBody, "{" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat sectionSteps = settings.sidewallSteps;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat sectionIndex = 0;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat newZ = 0;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat newHeight = 0;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \twhile ( sectionIndex < sectionSteps )" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t{" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tintersection = ( prevHeight - prevRayZ ) / ( prevHeight - currHeight + currRayZ - prevRayZ );" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tfinalTexOffset = prevTexOffset + intersection * deltaTex;" );
			IOUtils.AddFunctionLine( ref m_functionBody, m_useCurvature ? " \t \tnewZ = prevRayZ + intersection * ( currRayZ - prevRayZ );" : " \t \tnewZ = prevRayZ - intersection * layerHeight;" );

			string uvs2 = "uvs + finalTexOffset";
			if( m_texPort.DataType == WirePortDataType.SAMPLER3D )
				uvs2 = "float3(uvs.xy + finalTexOffset, uvs.z)";
			else if( m_texPort.DataType == WirePortDataType.SAMPLER2DARRAY )
				uvs2 = outsideGraph.IsSRP ? uvs2 + ", index" : "float3(" + uvs2 + ", index)";

			string samplingCall2 = GeneratorUtils.GenerateSamplingCall( ref dataCollector, m_texPort.DataType, textureProp, sampleState, uvs2, legacySampler, MipType.Derivative, "dx", "dy" );
			if ( stochastic )
			{
				if ( stochasticBuiltIn )
				{
					IOUtils.AddFunctionLine( ref m_functionBody, " \t \tPOMStochasticLattice( uvs + finalTexOffset, settings.stochasticContrast, false, stochasticOffset1, stochasticOffset2, stochasticOffset3, stochasticWeights );" );
				}
				IOUtils.AddFunctionLine( ref m_functionBody, " \t \tnewHeight = dot( " + GenerateStochasticHeight( ref dataCollector, "finalTexOffset", legacySampler ) + ", settings.heightMask );" );
			}
			else
			{
				IOUtils.AddFunctionLine( ref m_functionBody, " \t \tnewHeight = dot( " + samplingCall2 + ", settings.heightMask );" );
			}
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tif ( settings.invertHeight ) newHeight = 1.0 - newHeight;" );
			if ( m_useCurvature )
			{
				IOUtils.AddFunctionLine( ref m_functionBody, " \t \tif ( settings.useCurvature )" );
				IOUtils.AddFunctionLine( ref m_functionBody, " \t \t{" );
				IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \tresult.z = dot( settings.curvature, finalTexOffset * finalTexOffset );" );
				IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \tnewHeight *= 1 - result.z;" );
				IOUtils.AddFunctionLine( ref m_functionBody, " \t \t}" );
			}

			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tif ( newHeight > newZ )" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t{" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \tcurrTexOffset = finalTexOffset;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \tcurrHeight = newHeight;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \tcurrRayZ = newZ;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \tdeltaTex = intersection * deltaTex;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \tlayerHeight = intersection * layerHeight;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t}" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \telse" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t{" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \tprevTexOffset = finalTexOffset;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \tprevHeight = newHeight;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \tprevRayZ = newZ;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \tdeltaTex = ( 1 - intersection ) * deltaTex;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \tlayerHeight = ( 1 - intersection ) * layerHeight;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t}" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tsectionIndex++;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t}" );
			IOUtils.AddFunctionLine( ref m_functionBody, "}" );

			// Depth fraction (.z) of the displaced hit: linearly interpolate the crossing between the last
			// pair of samples that bracket the surface. currHeight is a filtered texture read, so this stays
			// smooth where the quantized ray height ( currRayZ ) would step/flicker - e.g. near-perpendicular
			// views/lights, where the march collapses to a single texel and resolves on coarse layer bounds.
			IOUtils.AddFunctionLine( ref m_functionBody, "float pomAfterH = currHeight - currRayZ;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float pomBeforeH = prevHeight - prevRayZ;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float pomCrossZ = currRayZ + ( pomAfterH / max( pomAfterH - pomBeforeH, 1e-5 ) ) * ( prevRayZ - currRayZ );" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float pomDepth = saturate( 1.0 - pomCrossZ );" );

			IOUtils.AddFunctionLine( ref m_functionBody, "if ( settings.useCurvature )" );
			IOUtils.AddFunctionLine( ref m_functionBody, "{" );
			if ( !dataCollector.IsSRP )
			{
				IOUtils.AddFunctionLine( ref m_functionBody, "#ifdef UNITY_PASS_SHADOWCASTER" );
				IOUtils.AddFunctionLine( ref m_functionBody, "if ( unity_LightShadowBias.z == 0.0 )" );
				IOUtils.AddFunctionLine( ref m_functionBody, "{" );
				IOUtils.AddFunctionLine( ref m_functionBody, "#endif" );
			}
			IOUtils.AddFunctionLine( ref m_functionBody, " \tclip( 1 - result.z );" );
			if ( !dataCollector.IsSRP )
			{
				IOUtils.AddFunctionLine( ref m_functionBody, "#ifdef UNITY_PASS_SHADOWCASTER" );
				IOUtils.AddFunctionLine( ref m_functionBody, "}" );
				IOUtils.AddFunctionLine( ref m_functionBody, "#endif" );
			}
			IOUtils.AddFunctionLine( ref m_functionBody, "}" );

			IOUtils.AddFunctionLine( ref m_functionBody, "if ( settings.clipEdges )" );
			IOUtils.AddFunctionLine( ref m_functionBody, "{" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \tresult.xy = uvs.xy + finalTexOffset;" );
			if ( !dataCollector.IsSRP )
			{
				IOUtils.AddFunctionLine( ref m_functionBody, "#ifdef UNITY_PASS_SHADOWCASTER" );
				IOUtils.AddFunctionLine( ref m_functionBody, "if ( unity_LightShadowBias.z == 0.0 )" );
				IOUtils.AddFunctionLine( ref m_functionBody, "{" );
				IOUtils.AddFunctionLine( ref m_functionBody, "#endif" );
			}
			IOUtils.AddFunctionLine( ref m_functionBody, " \tclip( min( result.xy, settings.tiling - result.xy ) );" );
			if ( !dataCollector.IsSRP )
			{
				IOUtils.AddFunctionLine( ref m_functionBody, "#ifdef UNITY_PASS_SHADOWCASTER" );
				IOUtils.AddFunctionLine( ref m_functionBody, "}" );
				IOUtils.AddFunctionLine( ref m_functionBody, "#endif" );
			}
			IOUtils.AddFunctionLine( ref m_functionBody, "}" );
			// .xy = parallax UV, .z = depth fraction (0 at ref plane, 1 deepest), see pomDepth above.
			IOUtils.AddFunctionLine( ref m_functionBody, "return float3( uvs.xy + finalTexOffset, pomDepth );" );
			IOUtils.CloseFunctionBody( ref m_functionBody );
		}

		private string GenerateStochasticHeight( ref MasterNodeDataCollector dataCollector, string texOffset, bool legacySampler )
		{
			string result = string.Empty;
			for ( int i = 1; i <= 3; i++ )
			{
				string uv = "uvs + " + texOffset + " + stochasticOffset" + i;
				if ( m_texPort.DataType == WirePortDataType.SAMPLER2DARRAY )
				{
					uv = UIUtils.CurrentWindow.OutsideGraph.IsSRP ? uv + ", index" : "float3( " + uv + ", index )";
				}
				result += ( i > 1 ? " + " : string.Empty ) + "stochasticWeights[ " + ( i - 1 ) + " ] * " + GeneratorUtils.GenerateSamplingCall( ref dataCollector, m_texPort.DataType, "heightMap", "samplerheightMap", uv, legacySampler, MipType.Derivative, "dx", "dy" );
			}
			return result;
		}

		// The planar march: the UV march's loop, stepping a projection-space position instead of a UV and
		// reading the height as the weighted sum of the projections, two for Biplanar and three for Triplanar.
		// useCurvature adds Clip Silhouette with an isotropic curvature, settings.curvature.x, and skipLowWeights
		// branches every height fetch on its weight.
		private void GeneratePlanarPOMFunction( ref MasterNodeDataCollector dataCollector, bool biplanar, bool useCurvature, bool skipLowWeights )
		{
			ParentGraph outsideGraph = UIUtils.CurrentWindow.OutsideGraph;
			// @diogo: a template-declared legacy sampler can only be sampled through the texXD intrinsics (#241)
			bool legacySampler = GeneratorUtils.IsLegacyTemplateSampler( m_texPort );
			bool array = m_texPort.DataType == WirePortDataType.SAMPLER2DARRAY;
			m_functionBody = string.Empty;
			m_functionName = "POM" + ( array ? "Array" : string.Empty ) + ( biplanar ? "Biplanar" : "Triplanar" ) + ( useCurvature ? "Curvature" : string.Empty ) + ( skipLowWeights ? "Skip" : string.Empty ) + ( legacySampler ? "Legacy" : string.Empty );
			string[] slots = biplanar ? new string[] { "projA", "projB" } : new string[] { "projX", "projY", "projZ" };
			string slotParams = biplanar ? "float2x3 projA, float2x3 projB, float2 weights" : "float2x3 projX, float2x3 projY, float2x3 projZ, float3 weights";

			string sampleParam = string.Empty;
			if ( array )
			{
				sampleParam = outsideGraph.IsSRP ? "TEXTURE2D_ARRAY(heightMap), SAMPLER(samplerheightMap), " : "UNITY_DECLARE_TEX2DARRAY_NOSAMPLER(heightMap), SamplerState samplerheightMap, ";
			}
			else
			{
				sampleParam = GeneratorUtils.GetPropertyDeclaraction( "heightMap", TextureType.Texture2D, ", ", legacySampler ) + GeneratorUtils.GetSamplerDeclaraction( "samplerheightMap", TextureType.Texture2D, ", ", legacySampler );
			}
			IOUtils.AddFunctionHeader( ref m_functionBody, "inline float4 " + m_functionName + "( " + sampleParam + "float3 pos, float3 dPdx, float3 dPdy, float3 normal, float3 viewDir, " + slotParams + ", int index, POMSettings settings )" );

			IOUtils.AddFunctionLine( ref m_functionBody, "float stepIndex = 0;" );
			// @diogo: the guarded rsqrt and divisor keep a constant zero normal (Surface Meta pass) from
			// folding to a division by zero; numSteps then falls back to the max samples
			IOUtils.AddFunctionLine( ref m_functionBody, "float numSteps = floor( lerp( (float)settings.maxSamples, (float)settings.minSamples, saturate( dot( normal, viewDir ) * rsqrt( max( dot( normal, normal ) * dot( viewDir, viewDir ), 1e-12 ) ) ) ) );" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float layerHeight = 1.0 / numSteps;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float viewDotNormal = dot( viewDir, normal );" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float3 plane = settings.parallax * viewDir / ( ( abs( viewDotNormal ) > 1e-5 ) ? viewDotNormal : 1e-5 );" );
			IOUtils.AddFunctionLine( ref m_functionBody, "pos += settings.refPlane * plane;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float3 deltaTex = -plane * layerHeight;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float3 prevTexOffset = 0;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float prevRayZ = 1.0f;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float prevHeight = 0.0f;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float3 currTexOffset = deltaTex;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float currRayZ = 1.0f - layerHeight;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float currHeight = 0.0f;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float intersection = 0;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float3 finalTexOffset = 0;" );
			if ( useCurvature )
			{
				IOUtils.AddFunctionLine( ref m_functionBody, "float curvatureZ = 0;" );
			}
			IOUtils.AddFunctionLine( ref m_functionBody, "while ( stepIndex < numSteps + 1 )" );
			IOUtils.AddFunctionLine( ref m_functionBody, "{" );
			string currSample = skipLowWeights ? AddPlanarSkipHeightLines( ref dataCollector, outsideGraph, slots, "currTexOffset", legacySampler, biplanar, "currSample", " \t" ) : GeneratePlanarHeight( ref dataCollector, outsideGraph, slots, "currTexOffset", legacySampler );
			IOUtils.AddFunctionLine( ref m_functionBody, " \tcurrHeight = dot( " + currSample + ", settings.heightMask );" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \tif ( settings.invertHeight ) currHeight = 1.0 - currHeight;" );
			if ( useCurvature )
			{
				// @diogo: the offset along the surface, normal is unit length
				IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat3 curvatureTangent = currTexOffset - normal * dot( currTexOffset, normal );" );
				IOUtils.AddFunctionLine( ref m_functionBody, " \tcurvatureZ = settings.curvature.x * dot( curvatureTangent, curvatureTangent );" );
				IOUtils.AddFunctionLine( ref m_functionBody, " \tcurrHeight *= 1 - curvatureZ;" );
			}
			IOUtils.AddFunctionLine( ref m_functionBody, " \tif ( stepIndex == 0 ) prevHeight = currHeight;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \tif ( currHeight > currRayZ )" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t{" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tstepIndex = numSteps + 1;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t}" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \telse" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t{" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tstepIndex++;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tprevTexOffset = currTexOffset;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tprevRayZ = currRayZ;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tprevHeight = currHeight;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tcurrTexOffset += deltaTex;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tcurrRayZ -= " + ( useCurvature ? "layerHeight * ( 1 - curvatureZ ) * ( 1 + settings.curvatureBias )" : "layerHeight" ) + ";" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t}" );
			IOUtils.AddFunctionLine( ref m_functionBody, "}" );

			IOUtils.AddFunctionLine( ref m_functionBody, "finalTexOffset = currTexOffset;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "if ( settings.sidewallSteps > 0 )" );
			IOUtils.AddFunctionLine( ref m_functionBody, "{" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat sectionSteps = settings.sidewallSteps;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat sectionIndex = 0;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat newZ = 0;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat newHeight = 0;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \twhile ( sectionIndex < sectionSteps )" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t{" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tintersection = ( prevHeight - prevRayZ ) / ( prevHeight - currHeight + currRayZ - prevRayZ );" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tfinalTexOffset = prevTexOffset + intersection * deltaTex;" );
			IOUtils.AddFunctionLine( ref m_functionBody, useCurvature ? " \t \tnewZ = prevRayZ + intersection * ( currRayZ - prevRayZ );" : " \t \tnewZ = prevRayZ - intersection * layerHeight;" );
			string newSample = skipLowWeights ? AddPlanarSkipHeightLines( ref dataCollector, outsideGraph, slots, "finalTexOffset", legacySampler, biplanar, "newSample", " \t \t" ) : GeneratePlanarHeight( ref dataCollector, outsideGraph, slots, "finalTexOffset", legacySampler );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tnewHeight = dot( " + newSample + ", settings.heightMask );" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tif ( settings.invertHeight ) newHeight = 1.0 - newHeight;" );
			if ( useCurvature )
			{
				// @diogo: the offset along the surface, normal is unit length
				IOUtils.AddFunctionLine( ref m_functionBody, " \t \tfloat3 curvatureTangent = finalTexOffset - normal * dot( finalTexOffset, normal );" );
				IOUtils.AddFunctionLine( ref m_functionBody, " \t \tcurvatureZ = settings.curvature.x * dot( curvatureTangent, curvatureTangent );" );
				IOUtils.AddFunctionLine( ref m_functionBody, " \t \tnewHeight *= 1 - curvatureZ;" );
			}
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tif ( newHeight > newZ )" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t{" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \tcurrTexOffset = finalTexOffset;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \tcurrHeight = newHeight;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \tcurrRayZ = newZ;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \tdeltaTex = intersection * deltaTex;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \tlayerHeight = intersection * layerHeight;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t}" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \telse" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t{" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \tprevTexOffset = finalTexOffset;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \tprevHeight = newHeight;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \tprevRayZ = newZ;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \tdeltaTex = ( 1 - intersection ) * deltaTex;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \tlayerHeight = ( 1 - intersection ) * layerHeight;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t}" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tsectionIndex++;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t}" );
			IOUtils.AddFunctionLine( ref m_functionBody, "}" );

			IOUtils.AddFunctionLine( ref m_functionBody, "float pomAfterH = currHeight - currRayZ;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float pomBeforeH = prevHeight - prevRayZ;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float pomCrossZ = currRayZ + ( pomAfterH / max( pomAfterH - pomBeforeH, 1e-5 ) ) * ( prevRayZ - currRayZ );" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float pomDepth = saturate( 1.0 - pomCrossZ );" );
			if ( useCurvature )
			{
				if ( !dataCollector.IsSRP )
				{
					IOUtils.AddFunctionLine( ref m_functionBody, "#ifdef UNITY_PASS_SHADOWCASTER" );
					IOUtils.AddFunctionLine( ref m_functionBody, "if ( unity_LightShadowBias.z == 0.0 )" );
					IOUtils.AddFunctionLine( ref m_functionBody, "{" );
					IOUtils.AddFunctionLine( ref m_functionBody, "#endif" );
				}
				IOUtils.AddFunctionLine( ref m_functionBody, "clip( 1 - curvatureZ );" );
				if ( !dataCollector.IsSRP )
				{
					IOUtils.AddFunctionLine( ref m_functionBody, "#ifdef UNITY_PASS_SHADOWCASTER" );
					IOUtils.AddFunctionLine( ref m_functionBody, "}" );
					IOUtils.AddFunctionLine( ref m_functionBody, "#endif" );
				}
			}
			// @diogo: .xyz = displaced position in projection space, .w = depth fraction as in the UV march
			IOUtils.AddFunctionLine( ref m_functionBody, "return float4( pos + finalTexOffset, pomDepth );" );
			IOUtils.CloseFunctionBody( ref m_functionBody );
		}

		private string GeneratePlanarHeight( ref MasterNodeDataCollector dataCollector, ParentGraph outsideGraph, string[] slots, string texOffset, bool legacySampler )
		{
			string result = string.Empty;
			for ( int i = 0; i < slots.Length; i++ )
			{
				result += ( i > 0 ? " + " : string.Empty ) + "weights[ " + i + " ] * " + GeneratePlanarSample( ref dataCollector, outsideGraph, slots[ i ], texOffset, legacySampler );
			}
			return result;
		}

		// Emits the weighted sum of the projections' height reads as statements into sampleVar, at indent, and
		// returns sampleVar. Every read sits behind a branch on its weight, except Biplanar's major projection.
		private string AddPlanarSkipHeightLines( ref MasterNodeDataCollector dataCollector, ParentGraph outsideGraph, string[] slots, string texOffset, bool legacySampler, bool biplanar, string sampleVar, string indent )
		{
			IOUtils.AddFunctionLine( ref m_functionBody, indent + "float4 " + sampleVar + " = 0;" );
			for ( int i = 0; i < slots.Length; i++ )
			{
				string accumulate = sampleVar + " += weights[ " + i + " ] * " + GeneratePlanarSample( ref dataCollector, outsideGraph, slots[ i ], texOffset, legacySampler ) + ";";
				if ( biplanar && i == 0 )
				{
					IOUtils.AddFunctionLine( ref m_functionBody, indent + accumulate );
				}
				else
				{
					IOUtils.AddFunctionLine( ref m_functionBody, indent + "UNITY_BRANCH if ( weights[ " + i + " ] > 0 )" );
					IOUtils.AddFunctionLine( ref m_functionBody, indent + "{" );
					IOUtils.AddFunctionLine( ref m_functionBody, indent + " \t" + accumulate );
					IOUtils.AddFunctionLine( ref m_functionBody, indent + "}" );
				}
			}
			return sampleVar;
		}

		// The explicit-gradient height read of one projection at pos + texOffset.
		private string GeneratePlanarSample( ref MasterNodeDataCollector dataCollector, ParentGraph outsideGraph, string slot, string texOffset, bool legacySampler )
		{
			string uv = "mul( " + slot + ", pos + " + texOffset + " )";
			if ( m_texPort.DataType == WirePortDataType.SAMPLER2DARRAY )
			{
				uv = outsideGraph.IsSRP ? uv + ", index" : "float3( " + uv + ", index )";
			}
			return GeneratorUtils.GenerateSamplingCall( ref dataCollector, m_texPort.DataType, "heightMap", "samplerheightMap", uv, legacySampler, MipType.Derivative, "mul( " + slot + ", dPdx )", "mul( " + slot + ", dPdy )" );
		}

		// The type the Relaxed Cone and Hierarchical marches sample the height map as, 2D or 2D Array.
		private WirePortDataType MarchTexType => ( m_texPort.DataType == WirePortDataType.SAMPLER2DARRAY ) ? WirePortDataType.SAMPLER2DARRAY : WirePortDataType.SAMPLER2D;

		// The token those marches' function names carry after the technique word, "Array" for a 2D Array.
		private string MarchArrayToken => ( MarchTexType == WirePortDataType.SAMPLER2DARRAY ) ? "Array" : string.Empty;

		// Those marches' height map and sampler parameter declarations.
		private string MarchSampleParams( bool legacySampler )
		{
			TextureType type = Constants.WireToTexture[ MarchTexType ];
			return GeneratorUtils.GetPropertyDeclaraction( "heightMap", type, ", ", legacySampler ) + GeneratorUtils.GetSamplerDeclaraction( "samplerheightMap", type, ", ", legacySampler );
		}

		// Those marches' height map coordinates at uv: uv itself, or uv and the index for a 2D Array, as the Layered
		// march builds them.
		private string MarchCoords( string uv )
		{
			string coords = uv;
			if ( MarchTexType == WirePortDataType.SAMPLER2DARRAY )
			{
				coords = UIUtils.CurrentWindow.OutsideGraph.IsSRP ? uv + ", index" : "float3( " + uv + ", index )";
			}
			return coords;
		}

		// The Relaxed Cone UV march: a cone search of up to numSteps, the Layered march's
		// view-angle blend of Min and Max Samples, then up to sidewallSteps of binary search. Returns the UV and
		// depth fraction the Layered march does.
		private void GenerateConeFunction( ref MasterNodeDataCollector dataCollector, POMMapping mapping, bool clipEdges )
		{
			// @diogo: a template-declared legacy sampler can only be sampled through the texXD intrinsics (#241)
			bool legacySampler = GeneratorUtils.IsLegacyTemplateSampler( m_texPort );
			m_functionBody = string.Empty;
			bool stochastic = mapping == POMMapping.Stochastic || mapping == POMMapping.StochasticCustom;
			if ( mapping == POMMapping.Stochastic )
			{
				AddStochasticFunctions( ref dataCollector );
			}
			string depthRead = m_useCurvature ? ReliefCurvedDepthRead : ReliefDepthRead;

			string sampleParam = MarchSampleParams( legacySampler );
			m_functionName = "POMCone" + MarchArrayToken + ( mapping == POMMapping.Stochastic ? "Stochastic" : mapping == POMMapping.StochasticCustom ? "StochasticCustom" : string.Empty ) + ( clipEdges ? "ClipEdges" : string.Empty ) + ( m_useCurvature ? "Curvature" : string.Empty ) + ( legacySampler ? "Legacy" : string.Empty );
			string customParams = ( mapping == POMMapping.StochasticCustom ) ? PomCustomFunctionParams : string.Empty;
			IOUtils.AddFunctionHeader( ref m_functionBody, "inline float3 " + m_functionName + "( " + sampleParam + "float2 uvs, float2 dx, float2 dy, float3 normalWorld, float3 viewWorld, float3 viewDirTan, int index, POMSettings settings" + ConeMaskParam + customParams + " )" );

			string samplingCall = GeneratorUtils.GenerateSamplingCall( ref dataCollector, MarchTexType, "heightMap", "samplerheightMap", MarchCoords( "p.xy" ), legacySampler, MipType.Derivative, "dx", "dy" );

			IOUtils.AddFunctionLine( ref m_functionBody, "float numSteps = floor( lerp( (float)settings.maxSamples, (float)settings.minSamples, saturate( dot( normalWorld, viewWorld ) ) ) );" );
			// Eye->surface ray in tangent space, scaled so a unit depth step moves the UV by the parallax offset.
			IOUtils.AddFunctionLine( ref m_functionBody, "float3 V = -normalize( viewDirTan );" );
			IOUtils.AddFunctionLine( ref m_functionBody, "V.z = abs( V.z );" );
			IOUtils.AddFunctionLine( ref m_functionBody, "V.xy *= settings.parallax;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float3 start = float3( uvs - settings.refPlane * V.xy / V.z, 0 );" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float3 p = start;" );
			if ( mapping == POMMapping.Stochastic )
			{
				IOUtils.AddFunctionLine( ref m_functionBody, "float2 stochasticOffset1, stochasticOffset2, stochasticOffset3;" );
				IOUtils.AddFunctionLine( ref m_functionBody, "float3 stochasticWeights;" );
			}
			if ( m_useCurvature )
			{
				IOUtils.AddFunctionLine( ref m_functionBody, "float curvatureZ = 0;" );
			}

			// Relaxed cone stepping: empty-space skipping using the precomputed cone ratio ( Cone Channel ),
			// height in the selected channel. Followed by a binary search to converge on the surface.
			IOUtils.AddFunctionLine( ref m_functionBody, "float3 v = V / V.z;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float dist = length( v.xy );" );
			IOUtils.AddFunctionLine( ref m_functionBody, "int i;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "for ( i = 0; i < numSteps; i++ )" );
			IOUtils.AddFunctionLine( ref m_functionBody, "{" );
			AddReliefSampleLines( ref dataCollector, mapping, samplingCall, legacySampler, " \t" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat height = saturate( " + depthRead + " - p.z );" );
			// @diogo: the smallest ratio is conservative for a fixed blend; the blend's own variation
			// is left to the binary search, like the overshoot relaxed cones already allow
			string coneRead = stochastic ? "min( dot( tex1, coneMask ), min( dot( tex2, coneMask ), dot( tex3, coneMask ) ) )" : "dot( tex, coneMask )";
			IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat cone_ratio = " + coneRead + ";" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat coneStep = cone_ratio * height / ( dist + cone_ratio );" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \tp += v * coneStep;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \tif ( coneStep < " + ReliefConvergedStep + " )" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tbreak;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "}" );
			// @diogo: guarded, the search starts halfway back along the cone steps and zero steps must keep
			// the cone hit; also keeps a constant 0 from reaching the loop, which FXC warns about
			IOUtils.AddFunctionLine( ref m_functionBody, "if ( settings.sidewallSteps > 0 )" );
			IOUtils.AddFunctionLine( ref m_functionBody, "{" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \tv *= p.z * 0.5;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \tp = start + v;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \tfor ( i = 0; i < settings.sidewallSteps; i++ )" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t{" );
			AddReliefSampleLines( ref dataCollector, mapping, samplingCall, legacySampler, " \t \t" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tfloat binaryDepth = " + depthRead + ";" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tif ( abs( binaryDepth - p.z ) < " + ReliefConvergedStep + " )" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \tbreak;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tv *= 0.5;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tif ( p.z < binaryDepth )" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \tp += v;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \telse" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \tp -= v;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t}" );
			IOUtils.AddFunctionLine( ref m_functionBody, "}" );

			if ( m_useCurvature )
			{
				AddReliefClipLine( ref dataCollector, "1 - curvatureZ" );
			}

			if ( clipEdges )
			{
				AddReliefClipLine( ref dataCollector, "min( p.xy, settings.tiling - p.xy )" );
			}

			// .xy = parallax UV, .z = depth fraction ( 0 at the ref plane, 1 deepest ), as the Layered march returns.
			IOUtils.AddFunctionLine( ref m_functionBody, "return float3( p.xy, saturate( p.z ) );" );
			IOUtils.CloseFunctionBody( ref m_functionBody );
		}

		// Emits clip( value ), kept off Built-In's shadow casting the way the Layered march's clips are.
		private void AddReliefClipLine( ref MasterNodeDataCollector dataCollector, string value )
		{
			if ( !dataCollector.IsSRP )
			{
				IOUtils.AddFunctionLine( ref m_functionBody, "#ifdef UNITY_PASS_SHADOWCASTER" );
				IOUtils.AddFunctionLine( ref m_functionBody, "if ( unity_LightShadowBias.z == 0.0 )" );
				IOUtils.AddFunctionLine( ref m_functionBody, "{" );
				IOUtils.AddFunctionLine( ref m_functionBody, "#endif" );
			}
			IOUtils.AddFunctionLine( ref m_functionBody, "clip( " + value + " );" );
			if ( !dataCollector.IsSRP )
			{
				IOUtils.AddFunctionLine( ref m_functionBody, "#ifdef UNITY_PASS_SHADOWCASTER" );
				IOUtils.AddFunctionLine( ref m_functionBody, "}" );
				IOUtils.AddFunctionLine( ref m_functionBody, "#endif" );
			}
		}

		// Emits the loop-body read of the height map at p.xy into tex, at indent, blending the three stochastic
		// copies when enabled, and with Clip Silhouette the curvature of the read into curvatureZ.
		private void AddReliefSampleLines( ref MasterNodeDataCollector dataCollector, POMMapping mapping, string samplingCall, bool legacySampler, string indent )
		{
			if ( mapping != POMMapping.Stochastic && mapping != POMMapping.StochasticCustom )
			{
				IOUtils.AddFunctionLine( ref m_functionBody, indent + "float4 tex = " + samplingCall + ";" );
			}
			else
			{
				if ( mapping == POMMapping.Stochastic )
				{
					IOUtils.AddFunctionLine( ref m_functionBody, indent + "POMStochasticLattice( p.xy, settings.stochasticContrast, false, stochasticOffset1, stochasticOffset2, stochasticOffset3, stochasticWeights );" );
				}
				for ( int i = 1; i <= 3; i++ )
				{
					string call = GeneratorUtils.GenerateSamplingCall( ref dataCollector, MarchTexType, "heightMap", "samplerheightMap", MarchCoords( "p.xy + stochasticOffset" + i ), legacySampler, MipType.Derivative, "dx", "dy" );
					IOUtils.AddFunctionLine( ref m_functionBody, indent + "float4 tex" + i + " = " + call + ";" );
				}
				IOUtils.AddFunctionLine( ref m_functionBody, indent + "float4 tex = stochasticWeights.x * tex1 + stochasticWeights.y * tex2 + stochasticWeights.z * tex3;" );
			}

			if ( m_useCurvature )
			{
				IOUtils.AddFunctionLine( ref m_functionBody, indent + "float2 curvatureOffset = p.xy - start.xy;" );
				IOUtils.AddFunctionLine( ref m_functionBody, indent + "curvatureZ = dot( settings.curvature, curvatureOffset * curvatureOffset );" );
			}
		}

		// The Hierarchical UV march: a max-height pyramid traversal ( maximum mipmaps, Tevs et al. 2008 and Drobot
		// 2009 ) of up to numSteps iterations, the Layered march's view-angle blend of Min and Max Samples, then up
		// to sidewallSteps of regula falsi on the filtered mip 0 within one texel of the hit. The traversal reads
		// each cell's mip at its texel centre, where filtering returns that texel. The Stochastic mappings traverse
		// the three copies' cells at once, bounded by the blend of their maxima. Returns the UV and depth fraction
		// the Layered march does.
		private void GenerateHierarchicalFunction( ref MasterNodeDataCollector dataCollector, POMMapping mapping, bool clipEdges )
		{
			// @diogo: a template-declared legacy sampler can only be sampled through the texXD intrinsics (#241)
			bool legacySampler = GeneratorUtils.IsLegacyTemplateSampler( m_texPort );
			m_functionBody = string.Empty;
			string depthRead = m_useCurvature ? ReliefCurvedDepthRead : ReliefDepthRead;
			bool stochastic = mapping == POMMapping.Stochastic || mapping == POMMapping.StochasticCustom;
			bool lattice = mapping == POMMapping.Stochastic;
			if ( lattice )
			{
				AddStochasticFunctions( ref dataCollector );
			}

			string sampleParam = MarchSampleParams( legacySampler );
			m_functionName = "POMHierarchical" + MarchArrayToken + ( lattice ? "Stochastic" : ( mapping == POMMapping.StochasticCustom ) ? "StochasticCustom" : string.Empty ) + ( clipEdges ? "ClipEdges" : string.Empty ) + ( m_useCurvature ? "Curvature" : string.Empty ) + ( legacySampler ? "Legacy" : string.Empty );
			string customParams = ( mapping == POMMapping.StochasticCustom ) ? PomCustomFunctionParams : string.Empty;
			IOUtils.AddFunctionHeader( ref m_functionBody, "inline float3 " + m_functionName + "( " + sampleParam + "float2 uvs, float2 dx, float2 dy, float3 normalWorld, float3 viewWorld, float3 viewDirTan, int index, POMSettings settings" + TexelSizeParam + customParams + " )" );

			string cellCall = GeneratorUtils.GenerateSamplingCall( ref dataCollector, MarchTexType, "heightMap", "samplerheightMap", MarchCoords( "frac( ( cell + 0.5 ) * ( cellSize * invSize ) )" ), legacySampler, MipType.MipLevel, "level" );

			IOUtils.AddFunctionLine( ref m_functionBody, "float numSteps = floor( lerp( (float)settings.maxSamples, (float)settings.minSamples, saturate( dot( normalWorld, viewWorld ) ) ) );" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float2 plane = settings.parallax * ( viewDirTan.xy / viewDirTan.z );" );
			IOUtils.AddFunctionLine( ref m_functionBody, "uvs += settings.refPlane * plane;" );
			// @diogo: the ray runs in mip 0 texels, rebased to this tile ( the pyramid repeats every UV unit ) to keep
			// them small; pos( depth ) = origin + dir * depth, depth 0 at the ref plane and 1 deepest
			IOUtils.AddFunctionLine( ref m_functionBody, "float size = texelSize.z;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float invSize = texelSize.x;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "int maxLevel = ( int )round( log2( size ) );" );
			if ( !stochastic )
			{
				IOUtils.AddFunctionLine( ref m_functionBody, "float2 origin = frac( uvs ) * size;" );
			}
			IOUtils.AddFunctionLine( ref m_functionBody, "float2 dir = -plane * size;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float dirLen = length( dir );" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float2 invDir = ( dir != 0 ) ? 1.0 / ( ( dir != 0 ) ? dir : 1 ) : 1e30;" );
			AddHierarchicalLevelLines();
			if ( m_useCurvature )
			{
				// @diogo: dot( curvature, offset * offset ) along the straight ray, offset = -plane * depth; for a
				// positive curvature it only grows with depth, so a cell's bound read at the ray stays conservative ahead
				IOUtils.AddFunctionLine( ref m_functionBody, "float planeCurvature = dot( settings.curvature, plane * plane );" );
				IOUtils.AddFunctionLine( ref m_functionBody, "float curvatureZ = 0;" );
			}

			HierarchicalSlot[] slots = null;
			if ( stochastic )
			{
				// @diogo: the copies share the UV ray and its walls, but each picks its own cells
				slots = new HierarchicalSlot[ 3 ];
				for ( int k = 0; k < slots.Length; k++ )
				{
					string suffix = ( k + 1 ).ToString();
					slots[ k ] = new HierarchicalSlot( suffix, "origin" + suffix, "dir", "invDir", "stochasticWeights[ " + k + " ]", false );
				}

				string skew = "float2x2( 1.0, 0.0, -0.5773503, 1.154701 )";
				if ( lattice )
				{
					// @diogo: rebased to the start's lattice square, as the texels are to the tile, to keep the part marched small
					IOUtils.AddFunctionLine( ref m_functionBody, "float2 skewStart = mul( " + skew + ", uvs * 3.464 );" );
					IOUtils.AddFunctionLine( ref m_functionBody, "float2 baseId0 = floor( skewStart );" );
					IOUtils.AddFunctionLine( ref m_functionBody, "float2 skewOrigin = skewStart - baseId0;" );
					IOUtils.AddFunctionLine( ref m_functionBody, "float2 skewDir = mul( " + skew + ", -plane * 3.464 );" );
					IOUtils.AddFunctionLine( ref m_functionBody, "float2 invSkewDir = ( skewDir != 0 ) ? 1.0 / ( ( skewDir != 0 ) ? skewDir : 1 ) : 1e30;" );
					IOUtils.AddFunctionLine( ref m_functionBody, "float diagDir = skewDir.x + skewDir.y;" );
					IOUtils.AddFunctionLine( ref m_functionBody, "float invDiagDir = ( diagDir != 0 ) ? 1.0 / ( ( diagDir != 0 ) ? diagDir : 1 ) : 1e30;" );
					IOUtils.AddFunctionLine( ref m_functionBody, "float2 stochasticOffset1, stochasticOffset2, stochasticOffset3;" );
					IOUtils.AddFunctionLine( ref m_functionBody, "float3 stochasticWeights;" );
					IOUtils.AddFunctionLine( ref m_functionBody, "float2 origin1, origin2, origin3;" );
				}
				else
				{
					for ( int k = 0; k < slots.Length; k++ )
					{
						IOUtils.AddFunctionLine( ref m_functionBody, "float2 " + slots[ k ].Origin + " = frac( uvs + stochasticOffset" + slots[ k ].Suffix + " ) * size;" );
					}
				}

				IOUtils.AddFunctionLine( ref m_functionBody, "UNITY_LOOP for ( int i = 0; i < numSteps; i++ )" );
				IOUtils.AddFunctionLine( ref m_functionBody, "{" );
				if ( lattice )
				{
					// @diogo: the lattice triangle the ray is in, picked ahead of the ray on its walls as the cells are;
					// its offsets match POMStochasticLattice's for the same triangle, sortSlots off
					IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat2 skewPos = skewOrigin + skewDir * depth;" );
					IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat2 skewCell = ( skewDir < 0 ) ? ceil( skewPos ) - 1 : floor( skewPos );" );
					IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat2 skewPickWall = skewCell + ( ( skewDir > 0 ) ? 1 : 0 );" );
					IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat2 skewPickDepth = ( skewDir != 0 ) ? ( skewPickWall - skewOrigin ) * invSkewDir : 1e30;" );
					IOUtils.AddFunctionLine( ref m_functionBody, " \tskewCell += ( skewPickDepth <= depth ) ? sign( skewDir ) : 0;" );
					IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat skewDiag = skewPos.x + skewPos.y;" );
					IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat diagCell = ( diagDir < 0 ) ? ceil( skewDiag ) - 1 : floor( skewDiag );" );
					IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat diagPickWall = diagCell + ( ( diagDir > 0 ) ? 1 : 0 );" );
					IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat diagPickDepth = ( diagDir != 0 ) ? ( diagPickWall - skewOrigin.x - skewOrigin.y ) * invDiagDir : 1e30;" );
					IOUtils.AddFunctionLine( ref m_functionBody, " \tdiagCell += ( diagPickDepth <= depth ) ? sign( diagDir ) : 0;" );
					IOUtils.AddFunctionLine( ref m_functionBody, " \tbool upper = diagCell > skewCell.x + skewCell.y;" );
					IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat2 baseId = baseId0 + skewCell;" );
					IOUtils.AddFunctionLine( ref m_functionBody, " \tstochasticOffset1 = POMStochasticHash( upper ? baseId + float2( 1, 1 ) : baseId );" );
					IOUtils.AddFunctionLine( ref m_functionBody, " \tstochasticOffset2 = POMStochasticHash( baseId + float2( 0, 1 ) );" );
					IOUtils.AddFunctionLine( ref m_functionBody, " \tstochasticOffset3 = POMStochasticHash( baseId + float2( 1, 0 ) );" );
					for ( int k = 0; k < slots.Length; k++ )
					{
						IOUtils.AddFunctionLine( ref m_functionBody, " \t" + slots[ k ].Origin + " = frac( uvs + stochasticOffset" + slots[ k ].Suffix + " ) * size;" );
					}
				}
				IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat exitDepth = 1e30;" );
				if ( !lattice )
				{
					IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat4 tex = 0;" );
				}
				for ( int k = 0; k < slots.Length; k++ )
				{
					AddHierarchicalCellLines( ref dataCollector, legacySampler, slots[ k ], !lattice );
				}

				string cellDepth = depthRead;
				if ( lattice )
				{
					// @diogo: the lattice edges are walls too, so each segment [ depth, exitDepth ] stays in one triangle,
					// where the offsets are fixed and the barycentrics affine along the ray
					IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat2 skewWall = skewCell + ( ( skewDir > 0 ) ? 1 : 0 );" );
					IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat2 skewWallDepth = ( skewDir != 0 ) ? ( skewWall - skewOrigin ) * invSkewDir : 1e30;" );
					IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat diagWall = diagCell + ( ( diagDir > 0 ) ? 1 : 0 );" );
					IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat diagWallDepth = ( diagDir != 0 ) ? ( diagWall - skewOrigin.x - skewOrigin.y ) * invDiagDir : 1e30;" );
					IOUtils.AddFunctionLine( ref m_functionBody, " \texitDepth = min( exitDepth, min( min( skewWallDepth.x, skewWallDepth.y ), diagWallDepth ) );" );
					IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat2 fracStart = skewPos - skewCell;" );
					IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat2 fracEnd = skewOrigin + skewDir * exitDepth - skewCell;" );
					IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat3 baryStart = upper ? float3( fracStart.x + fracStart.y - 1.0, 1.0 - fracStart.x, 1.0 - fracStart.y ) : float3( 1.0 - fracStart.x - fracStart.y, fracStart.y, fracStart.x );" );
					IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat3 baryEnd = upper ? float3( fracEnd.x + fracEnd.y - 1.0, 1.0 - fracEnd.x, 1.0 - fracEnd.y ) : float3( 1.0 - fracEnd.x - fracEnd.y, fracEnd.y, fracEnd.x );" );
					// @diogo: a weight peaks where its barycentric is highest and the others lowest, so these bound
					// the pow-normalised weights over the whole segment
					IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat3 baryHigh = pow( abs( max( max( baryStart, baryEnd ), 0 ) ), settings.stochasticContrast );" );
					IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat3 baryLow = pow( abs( max( min( baryStart, baryEnd ), 0 ) ), settings.stochasticContrast );" );
					IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat3 boundWeights = baryHigh / max( baryHigh + baryLow.yxx + baryLow.zzy, 1e-12 );" );
					// @diogo: read as heights per copy, the bound weights do not sum to 1; the real ones do, so the
					// blend never exceeds the highest copy either
					IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat3 cellHeights = float3( dot( tex1, settings.heightMask ), dot( tex2, settings.heightMask ), dot( tex3, settings.heightMask ) );" );
					IOUtils.AddFunctionLine( ref m_functionBody, " \tif ( settings.invertHeight ) cellHeights = 1.0 - cellHeights;" );
					IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat cellHeight = min( dot( boundWeights, cellHeights ), max( cellHeights.x, max( cellHeights.y, cellHeights.z ) ) );" );
					cellDepth = m_useCurvature ? "1.0 - cellHeight * ( 1 - curvatureZ )" : "1.0 - cellHeight";
				}
				AddHierarchicalCurvatureLine( " \t", "depth" );
				IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat cellDepth = " + cellDepth + ";" );
				AddHierarchicalStepLines( false );
				IOUtils.AddFunctionLine( ref m_functionBody, "}" );
			}
			else
			{
				IOUtils.AddFunctionLine( ref m_functionBody, "UNITY_LOOP for ( int i = 0; i < numSteps; i++ )" );
				IOUtils.AddFunctionLine( ref m_functionBody, "{" );
				IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat2 cellPos = ( origin + dir * depth ) * invCellSize;" );
				// @diogo: a ray moving towards -x / -y sitting exactly on a wall belongs to the cell ahead of it
				IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat2 cell = ( dir < 0 ) ? ceil( cellPos ) - 1 : floor( cellPos );" );
				// @diogo: a wall at the ray's depth is behind it, decided in depth space as the exit is; a pick bias kept
				// only the last exit's walls, so two walls at one depth traded it and stalled the march
				IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat2 pickWall = ( cell + ( ( dir > 0 ) ? 1 : 0 ) ) * cellSize;" );
				IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat2 pickDepth = ( dir != 0 ) ? ( pickWall - origin ) * invDir : 1e30;" );
				IOUtils.AddFunctionLine( ref m_functionBody, " \tcell += ( pickDepth <= depth ) ? sign( dir ) : 0;" );
				IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat4 tex = " + cellCall + ";" );
				AddHierarchicalCurvatureLine( " \t", "depth" );
				IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat cellDepth = " + depthRead + ";" );
				AddHierarchicalStepLines( true );
				IOUtils.AddFunctionLine( ref m_functionBody, "}" );
			}
			IOUtils.AddFunctionLine( ref m_functionBody, "depth = saturate( depth );" );
			AddHierarchicalRefineLines( ref dataCollector, legacySampler, depthRead, slots, lattice );

			if ( m_useCurvature )
			{
				AddHierarchicalCurvatureLine( string.Empty, "depth" );
				AddReliefClipLine( ref dataCollector, "1 - curvatureZ" );
			}

			IOUtils.AddFunctionLine( ref m_functionBody, "float2 hitUV = uvs - plane * depth;" );
			if ( clipEdges )
			{
				AddReliefClipLine( ref dataCollector, "min( hitUV, settings.tiling - hitUV )" );
			}

			// @diogo: .xy = parallax UV, .z = depth fraction, as the Layered march returns
			IOUtils.AddFunctionLine( ref m_functionBody, "return float3( hitUV, depth );" );
			IOUtils.CloseFunctionBody( ref m_functionBody );
		}

		// A height map copy the blended Hierarchical marches traverse together: the suffix of its loop variables, its
		// texel-space origin, its direction and that direction's reciprocal, and its blend weight. A branched copy is read behind a branch on its weight, as Skip Low Weights does.
		private struct HierarchicalSlot
		{
			public string Suffix;
			public string Origin;
			public string Dir;
			public string InvDir;
			public string Weight;
			public bool Branched;

			public HierarchicalSlot( string suffix, string origin, string dir, string invDir, string weight, bool branched )
			{
				Suffix = suffix;
				Origin = origin;
				Dir = dir;
				InvDir = invDir;
				Weight = weight;
				Branched = branched;
			}
		}

		// Emits the traversal's step down a level, or its exit once the ray is below a mip 0 texel, at indent.
		private void AddHierarchicalDescendLines( string indent )
		{
			IOUtils.AddFunctionLine( ref m_functionBody, indent + "if ( level == 0 )" );
			IOUtils.AddFunctionLine( ref m_functionBody, indent + "{" );
			IOUtils.AddFunctionLine( ref m_functionBody, indent + " \tbreak;" );
			IOUtils.AddFunctionLine( ref m_functionBody, indent + "}" );
			IOUtils.AddFunctionLine( ref m_functionBody, indent + "level--;" );
			IOUtils.AddFunctionLine( ref m_functionBody, indent + "cellSize *= 0.5;" );
			IOUtils.AddFunctionLine( ref m_functionBody, indent + "invCellSize *= 2;" );
		}

		// With Clip Silhouette, emits the curvature at ray depth into curvatureZ, at indent.
		private void AddHierarchicalCurvatureLine( string indent, string depth )
		{
			if ( m_useCurvature )
			{
				IOUtils.AddFunctionLine( ref m_functionBody, indent + "curvatureZ = planeCurvature * " + depth + " * " + depth + ";" );
			}
		}

		// Emits the traversal's starting level, from the dirLen of its fastest copy, and the ray's start at depth 0.
		private void AddHierarchicalLevelLines()
		{
			IOUtils.AddFunctionLine( ref m_functionBody, "int level = ( int )clamp( ceil( log2( max( dirLen, 1.0 ) ) ), 0.0, ( float )maxLevel );" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float cellSize = exp2( ( float )level );" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float invCellSize = 1.0 / cellSize;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float depth = 0;" );
		}

		// Emits the traversal's step on cellDepth inside the loop: through the nearest wall and up a level while the
		// ray stays above the cell, onto its floor and down a level once the floor comes first, or down a level from
		// below it. uvWalls emits the UV march's wall exit; the blended marches find exitDepth beforehand.
		private void AddHierarchicalStepLines( bool uvWalls )
		{
			IOUtils.AddFunctionLine( ref m_functionBody, " \tif ( depth < cellDepth )" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t{" );
			if ( uvWalls )
			{
				IOUtils.AddFunctionLine( ref m_functionBody, " \t \tfloat2 wall = ( cell + ( ( dir > 0 ) ? 1 : 0 ) ) * cellSize;" );
				IOUtils.AddFunctionLine( ref m_functionBody, " \t \tfloat2 wallDepth = ( dir != 0 ) ? ( wall - origin ) * invDir : 1e30;" );
				IOUtils.AddFunctionLine( ref m_functionBody, " \t \tfloat exitDepth = min( wallDepth.x, wallDepth.y );" );
			}
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tif ( exitDepth < cellDepth )" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t{" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \tdepth = exitDepth;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \tif ( level < maxLevel )" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \t{" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \t \tlevel++;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \t \tcellSize *= 2;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \t \tinvCellSize *= 0.5;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \t}" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t}" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \telse" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t{" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \tdepth = cellDepth;" );
			AddHierarchicalDescendLines( " \t \t \t" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t}" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t}" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \telse" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t{" );
			AddHierarchicalDescendLines( " \t \t" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t}" );
		}

		// Emits one copy's part of a blended traversal step inside the loop: its cell at the shared level, the cell's
		// texel added to tex at its weight, or kept in its own tex<suffix> without blend, and its nearest wall folded
		// into exitDepth.
		private void AddHierarchicalCellLines( ref MasterNodeDataCollector dataCollector, bool legacySampler, HierarchicalSlot slot, bool blend )
		{
			string s = slot.Suffix;
			string indent = slot.Branched ? " \t \t" : " \t";
			string call = GeneratorUtils.GenerateSamplingCall( ref dataCollector, MarchTexType, "heightMap", "samplerheightMap", MarchCoords( "frac( ( cell" + s + " + 0.5 ) * ( cellSize * invSize ) )" ), legacySampler, MipType.MipLevel, "level" );
			if ( slot.Branched )
			{
				IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat2 wallDepth" + s + " = 1e30;" );
				IOUtils.AddFunctionLine( ref m_functionBody, " \tUNITY_BRANCH if ( " + slot.Weight + " > 0 )" );
				IOUtils.AddFunctionLine( ref m_functionBody, " \t{" );
			}
			IOUtils.AddFunctionLine( ref m_functionBody, indent + "float2 cellPos" + s + " = ( " + slot.Origin + " + " + slot.Dir + " * depth ) * invCellSize;" );
			IOUtils.AddFunctionLine( ref m_functionBody, indent + "float2 cell" + s + " = ( " + slot.Dir + " < 0 ) ? ceil( cellPos" + s + " ) - 1 : floor( cellPos" + s + " );" );
			IOUtils.AddFunctionLine( ref m_functionBody, indent + "float2 pickWall" + s + " = ( cell" + s + " + ( ( " + slot.Dir + " > 0 ) ? 1 : 0 ) ) * cellSize;" );
			IOUtils.AddFunctionLine( ref m_functionBody, indent + "float2 pickDepth" + s + " = ( " + slot.Dir + " != 0 ) ? ( pickWall" + s + " - " + slot.Origin + " ) * " + slot.InvDir + " : 1e30;" );
			IOUtils.AddFunctionLine( ref m_functionBody, indent + "cell" + s + " += ( pickDepth" + s + " <= depth ) ? sign( " + slot.Dir + " ) : 0;" );
			IOUtils.AddFunctionLine( ref m_functionBody, indent + ( blend ? "tex += " + slot.Weight + " * " : "float4 tex" + s + " = " ) + call + ";" );
			IOUtils.AddFunctionLine( ref m_functionBody, indent + "float2 wall" + s + " = ( cell" + s + " + ( ( " + slot.Dir + " > 0 ) ? 1 : 0 ) ) * cellSize;" );
			IOUtils.AddFunctionLine( ref m_functionBody, indent + ( slot.Branched ? string.Empty : "float2 " ) + "wallDepth" + s + " = ( " + slot.Dir + " != 0 ) ? ( wall" + s + " - " + slot.Origin + " ) * " + slot.InvDir + " : 1e30;" );
			IOUtils.AddFunctionLine( ref m_functionBody, indent + "exitDepth = min( exitDepth, min( wallDepth" + s + ".x, wallDepth" + s + ".y ) );" );
			if ( slot.Branched )
			{
				IOUtils.AddFunctionLine( ref m_functionBody, " \t}" );
			}
		}

		// Emits up to sidewallSteps of regula falsi on the filtered height within one texel of the fastest copy
		// around the traversal hit. slots is null for the UV march's single copy; lattice re-evaluates the built-in
		// Stochastic lattice at every read.
		private void AddHierarchicalRefineLines( ref MasterNodeDataCollector dataCollector, bool legacySampler, string depthRead, HierarchicalSlot[] slots, bool lattice )
		{
			// @diogo: the guard keeps a constant 0 from reaching the loop, which FXC warns about
			IOUtils.AddFunctionLine( ref m_functionBody, "if ( settings.sidewallSteps > 0 )" );
			IOUtils.AddFunctionLine( ref m_functionBody, "{" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat span = 1.0 / max( dirLen, 1.0 );" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat a = saturate( depth - span );" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat b = saturate( depth + span );" );
			AddHierarchicalRefineReadLines( ref dataCollector, legacySampler, depthRead, slots, lattice, " \t", "float4 tex", "a", "float fa" );
			AddHierarchicalRefineReadLines( ref dataCollector, legacySampler, depthRead, slots, lattice, " \t", "tex", "b", "float fb" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \tif ( fa < 0 && fb >= 0 )" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t{" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tfor ( int j = 0; j < settings.sidewallSteps; j++ )" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t{" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \tfloat t = a + ( b - a ) * ( fa / ( fa - fb ) );" );
			AddHierarchicalRefineReadLines( ref dataCollector, legacySampler, depthRead, slots, lattice, " \t \t \t", "tex", "t", "float ft" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \tif ( ft < 0 )" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \t{" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \t \ta = t;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \t \tfa = ft;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \t}" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \telse" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \t{" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \t \tb = t;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \t \tfb = ft;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \t}" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \tdepth = t;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t}" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t}" );
			IOUtils.AddFunctionLine( ref m_functionBody, "}" );
		}

		// Emits the refinement's filtered mip 0 read at ray depth into texVar, the slots' copies blended at their
		// weights when given, then the ray's height above the surface there into resultVar, at indent.
		private void AddHierarchicalRefineReadLines( ref MasterNodeDataCollector dataCollector, bool legacySampler, string depthRead, HierarchicalSlot[] slots, bool lattice, string indent, string texVar, string depth, string resultVar )
		{
			if ( slots == null )
			{
				string call = GeneratorUtils.GenerateSamplingCall( ref dataCollector, MarchTexType, "heightMap", "samplerheightMap", MarchCoords( "( origin + dir * " + depth + " ) * invSize" ), legacySampler, MipType.MipLevel, "0" );
				IOUtils.AddFunctionLine( ref m_functionBody, indent + texVar + " = " + call + ";" );
			}
			else
			{
				if ( lattice )
				{
					IOUtils.AddFunctionLine( ref m_functionBody, indent + "POMStochasticLattice( uvs - plane * " + depth + ", settings.stochasticContrast, false, stochasticOffset1, stochasticOffset2, stochasticOffset3, stochasticWeights );" );
					for ( int k = 0; k < slots.Length; k++ )
					{
						IOUtils.AddFunctionLine( ref m_functionBody, indent + slots[ k ].Origin + " = frac( uvs + stochasticOffset" + slots[ k ].Suffix + " ) * size;" );
					}
				}

				bool branched = false;
				string blend = string.Empty;
				string[] calls = new string[ slots.Length ];
				for ( int k = 0; k < slots.Length; k++ )
				{
					calls[ k ] = GeneratorUtils.GenerateSamplingCall( ref dataCollector, MarchTexType, "heightMap", "samplerheightMap", MarchCoords( "( " + slots[ k ].Origin + " + " + slots[ k ].Dir + " * " + depth + " ) * invSize" ), legacySampler, MipType.MipLevel, "0" );
					blend += ( k > 0 ? " + " : string.Empty ) + slots[ k ].Weight + " * " + calls[ k ];
					branched |= slots[ k ].Branched;
				}

				if ( branched )
				{
					IOUtils.AddFunctionLine( ref m_functionBody, indent + texVar + " = 0;" );
					for ( int k = 0; k < slots.Length; k++ )
					{
						string accumulate = "tex += " + slots[ k ].Weight + " * " + calls[ k ] + ";";
						if ( slots[ k ].Branched )
						{
							IOUtils.AddFunctionLine( ref m_functionBody, indent + "UNITY_BRANCH if ( " + slots[ k ].Weight + " > 0 )" );
							IOUtils.AddFunctionLine( ref m_functionBody, indent + "{" );
							IOUtils.AddFunctionLine( ref m_functionBody, indent + " \t" + accumulate );
							IOUtils.AddFunctionLine( ref m_functionBody, indent + "}" );
						}
						else
						{
							IOUtils.AddFunctionLine( ref m_functionBody, indent + accumulate );
						}
					}
				}
				else
				{
					IOUtils.AddFunctionLine( ref m_functionBody, indent + texVar + " = " + blend + ";" );
				}
			}
			AddHierarchicalCurvatureLine( indent, depth );
			IOUtils.AddFunctionLine( ref m_functionBody, indent + resultVar + " = " + depth + " - " + depthRead + ";" );
		}

		// The planar Hierarchical march: the UV march's traversal of every projection at once, each in its own texel
		// space at the shared level, bounded by the weighted sum of their cells' maxima and stopped at the nearest of
		// their walls, then the refine on the weighted sum of their filtered heights. useCurvature adds Clip
		// Silhouette with the planar Relaxed Cone march's isotropic curvature, and skipLowWeights branches every projection
		// on its weight. Returns the position and depth fraction the planar Layered march does.
		private void GeneratePlanarHierarchicalFunction( ref MasterNodeDataCollector dataCollector, bool biplanar, bool useCurvature, bool skipLowWeights )
		{
			// @diogo: a template-declared legacy sampler can only be sampled through the texXD intrinsics (#241)
			bool legacySampler = GeneratorUtils.IsLegacyTemplateSampler( m_texPort );
			m_functionBody = string.Empty;
			string depthRead = useCurvature ? ReliefCurvedDepthRead : ReliefDepthRead;
			string[] projections = biplanar ? new string[] { "projA", "projB" } : new string[] { "projX", "projY", "projZ" };
			string slotParams = biplanar ? "float2x3 projA, float2x3 projB, float2 weights" : "float2x3 projX, float2x3 projY, float2x3 projZ, float3 weights";

			string sampleParam = MarchSampleParams( legacySampler );
			m_functionName = "POMHierarchical" + MarchArrayToken + ( biplanar ? "Biplanar" : "Triplanar" ) + ( useCurvature ? "Curvature" : string.Empty ) + ( skipLowWeights ? "Skip" : string.Empty ) + ( legacySampler ? "Legacy" : string.Empty );
			IOUtils.AddFunctionHeader( ref m_functionBody, "inline float4 " + m_functionName + "( " + sampleParam + "float3 pos, float3 dPdx, float3 dPdy, float3 normal, float3 viewDir, " + slotParams + ", int index, POMSettings settings" + TexelSizeParam + " )" );

			// @diogo: the guarded rsqrt and divisor keep a constant zero normal (Surface Meta pass) from
			// folding to a division by zero; numSteps then falls back to the max samples
			IOUtils.AddFunctionLine( ref m_functionBody, "float numSteps = floor( lerp( (float)settings.maxSamples, (float)settings.minSamples, saturate( dot( normal, viewDir ) * rsqrt( max( dot( normal, normal ) * dot( viewDir, viewDir ), 1e-12 ) ) ) ) );" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float viewDotNormal = dot( viewDir, normal );" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float3 plane = settings.parallax * viewDir / ( ( abs( viewDotNormal ) > 1e-5 ) ? viewDotNormal : 1e-5 );" );
			IOUtils.AddFunctionLine( ref m_functionBody, "pos += settings.refPlane * plane;" );
			// @diogo: each projection's ray runs in its own mip 0 texels, rebased to its tile as the UV march's is;
			// uv( depth ) = mul( proj, pos - plane * depth )
			IOUtils.AddFunctionLine( ref m_functionBody, "float size = texelSize.z;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float invSize = texelSize.x;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "int maxLevel = ( int )round( log2( size ) );" );
			HierarchicalSlot[] slots = new HierarchicalSlot[ projections.Length ];
			for ( int k = 0; k < projections.Length; k++ )
			{
				string suffix = k.ToString();
				slots[ k ] = new HierarchicalSlot( suffix, "origin" + suffix, "dir" + suffix, "invDir" + suffix, "weights[ " + k + " ]", skipLowWeights && !( biplanar && k == 0 ) );
				IOUtils.AddFunctionLine( ref m_functionBody, "float2 " + slots[ k ].Origin + " = frac( mul( " + projections[ k ] + ", pos ) ) * size;" );
				IOUtils.AddFunctionLine( ref m_functionBody, "float2 " + slots[ k ].Dir + " = -mul( " + projections[ k ] + ", plane ) * size;" );
				IOUtils.AddFunctionLine( ref m_functionBody, "float2 " + slots[ k ].InvDir + " = ( " + slots[ k ].Dir + " != 0 ) ? 1.0 / ( ( " + slots[ k ].Dir + " != 0 ) ? " + slots[ k ].Dir + " : 1 ) : 1e30;" );
			}

			// @diogo: the fastest projection Skip Low Weights reads sets the starting level and the refine span
			string dirLen = string.Empty;
			for ( int k = slots.Length - 1; k >= 0; k-- )
			{
				string term = slots[ k ].Branched ? "( ( " + slots[ k ].Weight + " > 0 ) ? length( " + slots[ k ].Dir + " ) : 0 )" : "length( " + slots[ k ].Dir + " )";
				dirLen = ( k == slots.Length - 1 ) ? term : "max( " + term + ", " + dirLen + " )";
			}
			IOUtils.AddFunctionLine( ref m_functionBody, "float dirLen = " + dirLen + ";" );
			AddHierarchicalLevelLines();
			if ( useCurvature )
			{
				// @diogo: the planar Relaxed Cone curvature of the offset -plane * depth along the surface; like the UV
				// march's, it only grows with depth for a positive curvature, so the bound stays conservative ahead
				IOUtils.AddFunctionLine( ref m_functionBody, "float3 planeTangent = plane - normal * dot( plane, normal );" );
				IOUtils.AddFunctionLine( ref m_functionBody, "float planeCurvature = settings.curvature.x * dot( planeTangent, planeTangent );" );
				IOUtils.AddFunctionLine( ref m_functionBody, "float curvatureZ = 0;" );
			}

			IOUtils.AddFunctionLine( ref m_functionBody, "UNITY_LOOP for ( int i = 0; i < numSteps; i++ )" );
			IOUtils.AddFunctionLine( ref m_functionBody, "{" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat exitDepth = 1e30;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat4 tex = 0;" );
			for ( int k = 0; k < slots.Length; k++ )
			{
				AddHierarchicalCellLines( ref dataCollector, legacySampler, slots[ k ], true );
			}
			AddHierarchicalCurvatureLine( " \t", "depth" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat cellDepth = " + depthRead + ";" );
			AddHierarchicalStepLines( false );
			IOUtils.AddFunctionLine( ref m_functionBody, "}" );
			IOUtils.AddFunctionLine( ref m_functionBody, "depth = saturate( depth );" );
			AddHierarchicalRefineLines( ref dataCollector, legacySampler, depthRead, slots, false );

			if ( useCurvature )
			{
				AddHierarchicalCurvatureLine( string.Empty, "depth" );
				AddReliefClipLine( ref dataCollector, "1 - curvatureZ" );
			}

			// @diogo: .xyz = displaced position in projection space, .w = depth fraction as in the UV march
			IOUtils.AddFunctionLine( ref m_functionBody, "return float4( pos - plane * depth, depth );" );
			IOUtils.CloseFunctionBody( ref m_functionBody );
		}

		// The planar Relaxed Cone march: the UV march's search over a projection-space position in
		// p.xyz, with the depth fraction in p.w, reading the height as the weighted sum of the projections. Returns
		// the position and depth fraction the planar Layered march does.
		private void GeneratePlanarConeFunction( ref MasterNodeDataCollector dataCollector, bool biplanar, bool useCurvature, bool skipLowWeights )
		{
			// @diogo: a template-declared legacy sampler can only be sampled through the texXD intrinsics (#241)
			bool legacySampler = GeneratorUtils.IsLegacyTemplateSampler( m_texPort );
			m_functionBody = string.Empty;
			string depthRead = useCurvature ? ReliefCurvedDepthRead : ReliefDepthRead;
			string[] slots = biplanar ? new string[] { "projA", "projB" } : new string[] { "projX", "projY", "projZ" };
			string slotParams = biplanar ? "float2x3 projA, float2x3 projB, float2 weights" : "float2x3 projX, float2x3 projY, float2x3 projZ, float3 weights";

			string sampleParam = MarchSampleParams( legacySampler );
			m_functionName = "POMCone" + MarchArrayToken + ( biplanar ? "Biplanar" : "Triplanar" ) + ( useCurvature ? "Curvature" : string.Empty ) + ( skipLowWeights ? "Skip" : string.Empty ) + ( legacySampler ? "Legacy" : string.Empty );
			IOUtils.AddFunctionHeader( ref m_functionBody, "inline float4 " + m_functionName + "( " + sampleParam + "float3 pos, float3 dPdx, float3 dPdy, float3 normal, float3 viewDir, " + slotParams + ", int index, POMSettings settings" + ConeMaskParam + " )" );

			// @diogo: the guarded rsqrt and divisor keep a constant zero normal (Surface Meta pass) from
			// folding to a division by zero; numSteps then falls back to the max samples
			IOUtils.AddFunctionLine( ref m_functionBody, "float numSteps = floor( lerp( (float)settings.maxSamples, (float)settings.minSamples, saturate( dot( normal, viewDir ) * rsqrt( max( dot( normal, normal ) * dot( viewDir, viewDir ), 1e-12 ) ) ) ) );" );
			// @diogo: plane is the projection-space offset of one unit of depth, the UV march's -V.xy / V.z
			IOUtils.AddFunctionLine( ref m_functionBody, "float viewDotNormal = dot( viewDir, normal );" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float3 plane = settings.parallax * viewDir / ( ( abs( viewDotNormal ) > 1e-5 ) ? viewDotNormal : 1e-5 );" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float4 start = float4( pos + settings.refPlane * plane, 0 );" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float4 p = start;" );
			if ( useCurvature )
			{
				IOUtils.AddFunctionLine( ref m_functionBody, "float curvatureZ = 0;" );
			}

			IOUtils.AddFunctionLine( ref m_functionBody, "float4 v = float4( -plane, 1 );" );
			for ( int k = 0; k < slots.Length; k++ )
			{
				IOUtils.AddFunctionLine( ref m_functionBody, "float dist" + k + " = length( mul( " + slots[ k ] + ", plane ) );" );
			}
			IOUtils.AddFunctionLine( ref m_functionBody, "int i;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "for ( i = 0; i < numSteps; i++ )" );
			IOUtils.AddFunctionLine( ref m_functionBody, "{" );
			AddPlanarReliefSampleLines( ref dataCollector, slots, legacySampler, biplanar, useCurvature, skipLowWeights, " \t" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat height = saturate( " + depthRead + " - p.w );" );

			// @diogo: each projection moves through its own UV space at dist UV units per unit depth, so the
			// smallest step any of them allows is the safe one; a projection without weight counts as height,
			// the most any of them allows, so a zero-weight Triplanar slot cannot stall the march
			for ( int k = 0; k < slots.Length; k++ )
			{
				IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat cone" + k + " = dot( tex" + k + ", coneMask );" );
			}

			// @diogo: the 1e-4 test also excludes every slot Skip Low Weights skips, whose tex stays zero; it
			// must never be narrower than the branch's weight > 0
			string coneStep = string.Empty;
			for ( int k = slots.Length - 1; k >= 0; k-- )
			{
				string term = "( weights[ " + k + " ] < 1e-4 ? height : cone" + k + " * height / ( dist" + k + " + cone" + k + " ) )";
				coneStep = ( k == slots.Length - 1 ) ? term : "min( " + term + ", " + coneStep + " )";
			}
			IOUtils.AddFunctionLine( ref m_functionBody, " \tfloat coneStep = " + coneStep + ";" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \tp += v * coneStep;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \tif ( coneStep < " + ReliefConvergedStep + " )" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tbreak;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "}" );
			// @diogo: guarded, the search starts halfway back along the cone steps and zero steps must keep
			// the cone hit; also keeps a constant 0 from reaching the loop, which FXC warns about
			IOUtils.AddFunctionLine( ref m_functionBody, "if ( settings.sidewallSteps > 0 )" );
			IOUtils.AddFunctionLine( ref m_functionBody, "{" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \tv *= p.w * 0.5;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \tp = start + v;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \tfor ( i = 0; i < settings.sidewallSteps; i++ )" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t{" );
			AddPlanarReliefSampleLines( ref dataCollector, slots, legacySampler, biplanar, useCurvature, skipLowWeights, " \t \t" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tfloat binaryDepth = " + depthRead + ";" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tif ( abs( binaryDepth - p.w ) < " + ReliefConvergedStep + " )" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \tbreak;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tv *= 0.5;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \tif ( p.w < binaryDepth )" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \tp += v;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \telse" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t \t \tp -= v;" );
			IOUtils.AddFunctionLine( ref m_functionBody, " \t}" );
			IOUtils.AddFunctionLine( ref m_functionBody, "}" );

			if ( useCurvature )
			{
				AddReliefClipLine( ref dataCollector, "1 - curvatureZ" );
			}

			// @diogo: .xyz = displaced position in projection space, .w = depth fraction as in the UV march
			IOUtils.AddFunctionLine( ref m_functionBody, "return float4( p.xyz, saturate( p.w ) );" );
			IOUtils.CloseFunctionBody( ref m_functionBody );
		}

		// Emits the loop-body read of every projection at p.xyz into tex0.., and their weighted sum into tex, at
		// indent. With Clip Silhouette, the isotropic curvature of the read goes into curvatureZ. With Skip Low
		// Weights every read but Biplanar's major one sits behind a branch on its weight, and a skipped tex0.. stays zero.
		private void AddPlanarReliefSampleLines( ref MasterNodeDataCollector dataCollector, string[] slots, bool legacySampler, bool biplanar, bool useCurvature, bool skipLowWeights, string indent )
		{
			string blend = string.Empty;
			for ( int k = 0; k < slots.Length; k++ )
			{
				string call = GeneratorUtils.GenerateSamplingCall( ref dataCollector, MarchTexType, "heightMap", "samplerheightMap", MarchCoords( "mul( " + slots[ k ] + ", p.xyz )" ), legacySampler, MipType.Derivative, "mul( " + slots[ k ] + ", dPdx )", "mul( " + slots[ k ] + ", dPdy )" );
				if ( skipLowWeights && !( biplanar && k == 0 ) )
				{
					IOUtils.AddFunctionLine( ref m_functionBody, indent + "float4 tex" + k + " = 0;" );
					IOUtils.AddFunctionLine( ref m_functionBody, indent + "UNITY_BRANCH if ( weights[ " + k + " ] > 0 )" );
					IOUtils.AddFunctionLine( ref m_functionBody, indent + "{" );
					IOUtils.AddFunctionLine( ref m_functionBody, indent + " \ttex" + k + " = " + call + ";" );
					IOUtils.AddFunctionLine( ref m_functionBody, indent + "}" );
				}
				else
				{
					IOUtils.AddFunctionLine( ref m_functionBody, indent + "float4 tex" + k + " = " + call + ";" );
				}
				blend += ( k > 0 ? " + " : string.Empty ) + "weights[ " + k + " ] * tex" + k;
			}
			IOUtils.AddFunctionLine( ref m_functionBody, indent + "float4 tex = " + blend + ";" );

			if ( useCurvature )
			{
				// @diogo: the offset along the surface, normal is unit length
				IOUtils.AddFunctionLine( ref m_functionBody, indent + "float3 curvatureOffset = p.xyz - start.xyz;" );
				IOUtils.AddFunctionLine( ref m_functionBody, indent + "float3 curvatureTangent = curvatureOffset - normal * dot( curvatureOffset, normal );" );
				IOUtils.AddFunctionLine( ref m_functionBody, indent + "curvatureZ = settings.curvature.x * dot( curvatureTangent, curvatureTangent );" );
			}
		}

		// Builds the Coords output's struct value for the selected mapping's family and stores it as the port's
		// local value, or reports why it cannot. resultVar is the march result: UV in .xy, or the displaced
		// projection-space position in .xyz for the planar mappings, whose struct also carries the projection.
		internal static void GenerateMappingStruct( ref MasterNodeDataCollector dataCollector, int uniqueId, PrecisionType precision, string nodeName, OutputPort mappingPort, POMMapping selected, POMMapping mapping, POMPlanarProjection projection, StructDefinitionData definition, string mappingVar,
			string resultVar, string settingsVar, string[] stochasticInputs, string textcoords, string[] projections, string weights, string planarNormal, POMPlanarSpace space )
		{
			int family = MappingFamily( selected );
			if ( definition == null || definition.Fields.Count < ( ( family == 0 ) ? 4 : 8 ) )
			{
				UIUtils.ShowMessage( uniqueId, string.Format( MissingMappingStructError, nodeName, MappingFamilyName( family ) ), MessageSeverity.Error );
				mappingPort.SetLocalValue( mappingPort.ErrorValue, dataCollector.PortCategory );
			}
			else if ( definition.DeclarationMode == VariableMode.Create && !dataCollector.AddStruct( uniqueId, definition.CodeName, definition.BuildDeclaration( precision ) ) )
			{
				UIUtils.ShowMessage( uniqueId, string.Format( MappingStructClashError, definition.CodeName ), MessageSeverity.Error );
				mappingPort.SetLocalValue( mappingPort.ErrorValue, dataCollector.PortCategory );
			}
			else
			{
				string typeName = definition.CodeName;
				string[] fields = new string[ ( family == 0 ) ? 4 : 8 ];
				for ( int i = 0; i < fields.Length; i++ )
				{
					fields[ i ] = mappingVar + "." + definition.Fields[ i ].Name;
				}

				dataCollector.AddLocalVariable( uniqueId, typeName + " " + mappingVar + " = ( " + typeName + " )0;" );
				if ( family != 0 )
				{
					// @diogo: a planar struct can only be filled by a planar march, it stays zeroed while one falls back
					if ( IsPlanar( mapping ) )
					{
						for ( int i = 0; i < projections.Length; i++ )
						{
							dataCollector.AddLocalVariable( uniqueId, fields[ i ] + " = mul( " + projections[ i ] + ", " + resultVar + ".xyz );" );
						}
						dataCollector.AddLocalVariable( uniqueId, fields[ 3 ] + " = " + weights + ";" );
						dataCollector.AddLocalVariable( uniqueId, fields[ 4 ] + " = " + ( ( projection == POMPlanarProjection.Biplanar ) ? "1" : "0" ) + ";" );
						dataCollector.AddLocalVariable( uniqueId, fields[ 5 ] + " = " + resultVar + ".xyz;" );
						dataCollector.AddLocalVariable( uniqueId, fields[ 6 ] + " = " + planarNormal + ";" );
						dataCollector.AddLocalVariable( uniqueId, fields[ 7 ] + " = " + ( ( space == POMPlanarSpace.Object ) ? "1" : "0" ) + ";" );
					}
				}
				else if ( mapping == POMMapping.Stochastic )
				{
					dataCollector.AddLocalVariable( uniqueId, "POMStochasticLattice( " + resultVar + ".xy, " + settingsVar + ".stochasticContrast, true, " + fields[ 0 ] + ", " + fields[ 1 ] + ", " + fields[ 2 ] + ", " + fields[ 3 ] + " );" );
					for ( int i = 0; i < 3; i++ )
					{
						dataCollector.AddLocalVariable( uniqueId, fields[ i ] + " += " + resultVar + ".xy;" );
					}
				}
				else if ( mapping == POMMapping.StochasticCustom )
				{
					for ( int i = 0; i < 3; i++ )
					{
						dataCollector.AddLocalVariable( uniqueId, fields[ i ] + " = " + stochasticInputs[ i ] + " + " + resultVar + ".xy - " + textcoords + ";" );
					}
					dataCollector.AddLocalVariable( uniqueId, fields[ 3 ] + " = " + stochasticInputs[ 3 ] + ";" );
				}
				else
				{
					for ( int i = 0; i < 3; i++ )
					{
						dataCollector.AddLocalVariable( uniqueId, fields[ i ] + " = " + resultVar + ".xy;" );
					}
					dataCollector.AddLocalVariable( uniqueId, fields[ 3 ] + " = float3( 1, 0, 0 );" );
				}
				mappingPort.SetLocalValue( mappingVar, dataCollector.PortCategory );
			}
		}

		// Emits the per-pixel setup the planar marches share and returns the projection-space position P. The
		// normal, view and weights come back as locals, projections as the X, Y and Z matrices, and slots as the
		// argument list the march takes: A, B and their weights for Biplanar, X, Y, Z and weights for Triplanar.
		// customPorts are Position, Normal and View Dir. skipLowWeights cuts the Triplanar weights so the march's
		// branches can skip the low ones.
		internal static string GeneratePlanarSetup( ref MasterNodeDataCollector dataCollector, int uniqueId, PrecisionType precision, string prefix, string outputId, POMMapping mapping, POMPlanarProjection projection, POMPlanarSpace space,
			InputPort[] customPorts, InputPort weightsPort, InputPort tilingPort, Vector2 defaultTiling, InputPort falloffPort, float defaultFalloff, bool skipLowWeights, string normalWS, string viewDirWS,
			out string normal, out string view, out string[] projections, out string weights, out string slots )
		{
			string position;
			string normalSource;
			if ( mapping == POMMapping.TriplanarCustom )
			{
				position = customPorts[ 0 ].GeneratePortInstructions( ref dataCollector );
				normalSource = customPorts[ 1 ].GeneratePortInstructions( ref dataCollector );
				view = customPorts[ 2 ].GeneratePortInstructions( ref dataCollector );
			}
			else if ( space == POMPlanarSpace.Object )
			{
				position = GeneratorUtils.GenerateVertexPosition( ref dataCollector, uniqueId, WirePortDataType.FLOAT3 );
				normalSource = GeneratorUtils.GenerateVertexNormal( ref dataCollector, uniqueId, precision );

				// @diogo: transformed as a direction and left unnormalized, the march only reads it
				// through V / dot( V, N ), which does not depend on its length
				view = "mul( ( float3x3 )" + ( dataCollector.IsSRP ? "GetWorldToObjectMatrix()" : "unity_WorldToObject" ) + ", " + viewDirWS + " )";
			}
			else
			{
				position = GeneratorUtils.GenerateWorldPosition( ref dataCollector, uniqueId );
				normalSource = normalWS;
				view = viewDirWS;
			}

			AddPlanarFunctions( ref dataCollector, mapping, projection );
			normal = prefix + "PlanarNormal" + outputId;
			dataCollector.AddLocalVariable( uniqueId, precision, WirePortDataType.FLOAT3, normal, "POMSafeNormalize( " + normalSource + " )" );

			string tiling = tilingPort.IsConnected ? tilingPort.GeneratePortInstructions( ref dataCollector ) : "float2( " + defaultTiling.x + ", " + defaultTiling.y + " )";
			string falloff = string.Empty;
			if ( UsesFalloff( mapping, projection ) )
			{
				falloff = falloffPort.IsConnected ? falloffPort.GeneratePortInstructions( ref dataCollector ) : defaultFalloff.ToString();
			}

			projections = new string[] { prefix + "ProjX" + outputId, prefix + "ProjY" + outputId, prefix + "ProjZ" + outputId };
			weights = prefix + "PlanarWeights" + outputId;
			dataCollector.AddLocalVariable( uniqueId, "float2x3 " + projections[ 0 ] + ", " + projections[ 1 ] + ", " + projections[ 2 ] + ";" );
			dataCollector.AddLocalVariable( uniqueId, "POMPlanarProjections( " + normal + ", " + tiling + ", " + projections[ 0 ] + ", " + projections[ 1 ] + ", " + projections[ 2 ] + " );" );
			if ( IsBiplanar( mapping, projection ) )
			{
				string[] slotProjections = { prefix + "ProjA" + outputId, prefix + "ProjB" + outputId };
				string slotWeights = prefix + "SlotWeights" + outputId;
				dataCollector.AddLocalVariable( uniqueId, "float2x3 " + slotProjections[ 0 ] + ", " + slotProjections[ 1 ] + ";" );
				dataCollector.AddLocalVariable( uniqueId, "float2 " + slotWeights + ";" );
				dataCollector.AddLocalVariable( uniqueId, "float3 " + weights + ";" );
				dataCollector.AddLocalVariable( uniqueId, "POMBiplanarSetup( " + normal + ", " + falloff + ", " + projections[ 0 ] + ", " + projections[ 1 ] + ", " + projections[ 2 ] + ", " + slotProjections[ 0 ] + ", " + slotProjections[ 1 ] + ", " + slotWeights + ", " + weights + " );" );
				slots = slotProjections[ 0 ] + ", " + slotProjections[ 1 ] + ", " + slotWeights;
			}
			else
			{
				string weightsValue = UsesWeightsInput( mapping, projection ) ? weightsPort.GeneratePortInstructions( ref dataCollector ) : "POMTriplanarWeights( " + normal + ", " + falloff + " )";
				dataCollector.AddLocalVariable( uniqueId, precision, WirePortDataType.FLOAT3, weights, weightsValue );
				if ( skipLowWeights )
				{
					// @diogo: Triplanar Sample's continuous cut; the pow weights are never exactly zero
					dataCollector.AddLocalVariable( uniqueId, weights + " = max( " + weights + " - " + SkipThreshold + ", 0 );" );
					dataCollector.AddLocalVariable( uniqueId, weights + " /= max( " + weights + ".x + " + weights + ".y + " + weights + ".z, 1e-5 );" );
				}
				slots = projections[ 0 ] + ", " + projections[ 1 ] + ", " + projections[ 2 ] + ", " + weights;
			}
			return position;
		}

		// Adds the per-pixel planar setup helpers. The projections follow Triplanar Sample's zy, xz and xy
		// swizzles and signs, as matrices so one mul gives a UV and, from the position derivatives, its gradients.
		internal static void AddPlanarFunctions( ref MasterNodeDataCollector dataCollector, POMMapping mapping, POMPlanarProjection projection )
		{
			// @diogo: a plain normalize warns on the constant zero normal some passes feed it ( Surface Meta )
			string normalizeBody = string.Empty;
			IOUtils.AddFunctionHeader( ref normalizeBody, "inline float3 POMSafeNormalize( float3 n )" );
			IOUtils.AddFunctionLine( ref normalizeBody, "return n * rsqrt( max( dot( n, n ), 1e-12 ) );" );
			IOUtils.CloseFunctionBody( ref normalizeBody );
			dataCollector.AddFunction( "POMSafeNormalize", normalizeBody );

			string projectionsBody = string.Empty;
			IOUtils.AddFunctionHeader( ref projectionsBody, "inline void POMPlanarProjections( float3 normal, float2 tiling, out float2x3 projX, out float2x3 projY, out float2x3 projZ )" );
			IOUtils.AddFunctionLine( ref projectionsBody, "float3 nsign = sign( normal );" );
			IOUtils.AddFunctionLine( ref projectionsBody, "projX = float2x3( 0, 0, nsign.x * tiling.x, 0, tiling.y, 0 );" );
			IOUtils.AddFunctionLine( ref projectionsBody, "projY = float2x3( nsign.y * tiling.x, 0, 0, 0, 0, tiling.y );" );
			IOUtils.AddFunctionLine( ref projectionsBody, "projZ = float2x3( -nsign.z * tiling.x, 0, 0, 0, tiling.y, 0 );" );
			IOUtils.CloseFunctionBody( ref projectionsBody );
			dataCollector.AddFunction( "POMPlanarProjections", projectionsBody );

			if ( IsBiplanar( mapping, projection ) )
			{
				// @diogo: the biplanar axis selection and weights; selects instead of indexing by
				// ma / me, which compiles the same through DXC, FXC and HLSLcc
				string biplanarBody = string.Empty;
				IOUtils.AddFunctionHeader( ref biplanarBody, "inline void POMBiplanarSetup( float3 normal, float falloff, float2x3 projX, float2x3 projY, float2x3 projZ, out float2x3 projA, out float2x3 projB, out float2 weightsAB, out float3 weights )" );
				IOUtils.AddFunctionLine( ref biplanarBody, "float3 a = abs( normal * rsqrt( max( dot( normal, normal ), 1e-12 ) ) );" );
				IOUtils.AddFunctionLine( ref biplanarBody, "int ma = ( a.x > a.y && a.x > a.z ) ? 0 : ( ( a.y > a.z ) ? 1 : 2 );" );
				IOUtils.AddFunctionLine( ref biplanarBody, "int mi = ( a.x <= a.y && a.x <= a.z ) ? 0 : ( ( a.y <= a.z ) ? 1 : 2 );" );
				IOUtils.AddFunctionLine( ref biplanarBody, "int me = 3 - ma - mi;" );
				IOUtils.AddFunctionLine( ref biplanarBody, "projA = float2x3( ma == 0 ? projX[ 0 ] : ( ma == 1 ? projY[ 0 ] : projZ[ 0 ] ), ma == 0 ? projX[ 1 ] : ( ma == 1 ? projY[ 1 ] : projZ[ 1 ] ) );" );
				IOUtils.AddFunctionLine( ref biplanarBody, "projB = float2x3( me == 0 ? projX[ 0 ] : ( me == 1 ? projY[ 0 ] : projZ[ 0 ] ), me == 0 ? projX[ 1 ] : ( me == 1 ? projY[ 1 ] : projZ[ 1 ] ) );" );
				IOUtils.AddFunctionLine( ref biplanarBody, "float wA = ma == 0 ? a.x : ( ma == 1 ? a.y : a.z );" );
				IOUtils.AddFunctionLine( ref biplanarBody, "float wB = me == 0 ? a.x : ( me == 1 ? a.y : a.z );" );
				IOUtils.AddFunctionLine( ref biplanarBody, "float2 w = saturate( ( float2( wA, wB ) - 0.5773 ) / ( 1.0 - 0.5773 ) );" );
				// @diogo: blends by the median-to-major ratio raised to the falloff, so the pair sums to 1
				// without a floor on the major weight, which made the weights jump near the diagonals
				IOUtils.AddFunctionLine( ref biplanarBody, "float r = pow( w.y / max( w.x, 1e-5 ), max( falloff, 1e-3 ) );" );
				IOUtils.AddFunctionLine( ref biplanarBody, "weightsAB = float2( 1 / ( 1 + r ), r / ( 1 + r ) );" );
				IOUtils.AddFunctionLine( ref biplanarBody, "weights = float3( ma == 0 ? weightsAB.x : ( me == 0 ? weightsAB.y : 0 ), ma == 1 ? weightsAB.x : ( me == 1 ? weightsAB.y : 0 ), ma == 2 ? weightsAB.x : ( me == 2 ? weightsAB.y : 0 ) );" );
				IOUtils.CloseFunctionBody( ref biplanarBody );
				dataCollector.AddFunction( "POMBiplanarSetup", biplanarBody );
			}
			else if ( mapping == POMMapping.Triplanar )
			{
				string triplanarBody = string.Empty;
				IOUtils.AddFunctionHeader( ref triplanarBody, "inline float3 POMTriplanarWeights( float3 normal, float falloff )" );
				IOUtils.AddFunctionLine( ref triplanarBody, "float3 weights = pow( max( abs( normal ), 1e-5 ), falloff );" );
				IOUtils.AddFunctionLine( ref triplanarBody, "weights /= ( weights.x + weights.y + weights.z ) + 0.00001;" );
				IOUtils.AddFunctionLine( ref triplanarBody, "return weights;" );
				IOUtils.CloseFunctionBody( ref triplanarBody );
				dataCollector.AddFunction( "POMTriplanarWeights", triplanarBody );
			}
		}

		// @diogo: same lattice, constants and hash as the Stochastic Tiling function and the Hash 22 node,
		// so maps sampled through that function at the displaced UV line up with the marched height
		internal static void AddStochasticFunctions( ref MasterNodeDataCollector dataCollector )
		{
			string hashBody = string.Empty;
			IOUtils.AddFunctionHeader( ref hashBody, "inline float2 POMStochasticHash( float2 p )" );
			IOUtils.AddFunctionLine( ref hashBody, "float3 p3 = frac( p.xyx * float3( 0.1031, 0.1030, 0.0973 ) );" );
			IOUtils.AddFunctionLine( ref hashBody, "p3 += dot( p3, p3.yzx + 33.33 );" );
			IOUtils.AddFunctionLine( ref hashBody, "return frac( ( p3.xx + p3.yz ) * p3.zy );" );
			IOUtils.CloseFunctionBody( ref hashBody );
			dataCollector.AddFunction( "POMStochasticHash", hashBody );

			string latticeBody = string.Empty;
			IOUtils.AddFunctionHeader( ref latticeBody, "inline void POMStochasticLattice( float2 uv, float contrast, bool sortSlots, out float2 offset1, out float2 offset2, out float2 offset3, out float3 weights )" );
			IOUtils.AddFunctionLine( ref latticeBody, "float2 skewedCoord = mul( float2x2( 1.0, 0.0, -0.5773503, 1.154701 ), uv * 3.464 );" );
			IOUtils.AddFunctionLine( ref latticeBody, "float2 baseId = floor( skewedCoord );" );
			IOUtils.AddFunctionLine( ref latticeBody, "float3 temp = float3( frac( skewedCoord ), 0 );" );
			IOUtils.AddFunctionLine( ref latticeBody, "temp.z = 1.0 - temp.x - temp.y;" );
			IOUtils.AddFunctionLine( ref latticeBody, "if ( temp.z > 0.0 )" );
			IOUtils.AddFunctionLine( ref latticeBody, "{" );
			IOUtils.AddFunctionLine( ref latticeBody, " \tweights = temp.zyx;" );
			IOUtils.AddFunctionLine( ref latticeBody, " \toffset1 = POMStochasticHash( baseId );" );
			IOUtils.AddFunctionLine( ref latticeBody, " \toffset2 = POMStochasticHash( baseId + float2( 0, 1 ) );" );
			IOUtils.AddFunctionLine( ref latticeBody, " \toffset3 = POMStochasticHash( baseId + float2( 1, 0 ) );" );
			IOUtils.AddFunctionLine( ref latticeBody, "}" );
			IOUtils.AddFunctionLine( ref latticeBody, "else" );
			IOUtils.AddFunctionLine( ref latticeBody, "{" );
			IOUtils.AddFunctionLine( ref latticeBody, " \tweights = float3( -temp.z, 1.0 - temp.x, 1.0 - temp.y );" );
			IOUtils.AddFunctionLine( ref latticeBody, " \toffset1 = POMStochasticHash( baseId + float2( 1, 1 ) );" );
			IOUtils.AddFunctionLine( ref latticeBody, " \toffset2 = POMStochasticHash( baseId + float2( 0, 1 ) );" );
			IOUtils.AddFunctionLine( ref latticeBody, " \toffset3 = POMStochasticHash( baseId + float2( 1, 0 ) );" );
			IOUtils.AddFunctionLine( ref latticeBody, "}" );
			// @diogo: slots follow a three-colouring of the lattice vertices, so an output UV only changes
			// vertex where its weight is zero and plain samples of it get no mip seams
			IOUtils.AddFunctionLine( ref latticeBody, "if ( sortSlots )" );
			IOUtils.AddFunctionLine( ref latticeBody, "{" );
			IOUtils.AddFunctionLine( ref latticeBody, " \tfloat slot = baseId.x - baseId.y;" );
			IOUtils.AddFunctionLine( ref latticeBody, " \tslot -= 3.0 * floor( slot / 3.0 );" );
			IOUtils.AddFunctionLine( ref latticeBody, " \tfloat2 swapped = offset1;" );
			IOUtils.AddFunctionLine( ref latticeBody, " \tif ( slot < 0.5 )" );
			IOUtils.AddFunctionLine( ref latticeBody, " \t{" );
			IOUtils.AddFunctionLine( ref latticeBody, " \t \tswapped = offset2;" );
			IOUtils.AddFunctionLine( ref latticeBody, " \t \toffset2 = offset3;" );
			IOUtils.AddFunctionLine( ref latticeBody, " \t \toffset3 = swapped;" );
			IOUtils.AddFunctionLine( ref latticeBody, " \t \tweights = weights.xzy;" );
			IOUtils.AddFunctionLine( ref latticeBody, " \t}" );
			IOUtils.AddFunctionLine( ref latticeBody, " \telse if ( slot < 1.5 )" );
			IOUtils.AddFunctionLine( ref latticeBody, " \t{" );
			IOUtils.AddFunctionLine( ref latticeBody, " \t \toffset1 = offset2;" );
			IOUtils.AddFunctionLine( ref latticeBody, " \t \toffset2 = swapped;" );
			IOUtils.AddFunctionLine( ref latticeBody, " \t \tweights = weights.yxz;" );
			IOUtils.AddFunctionLine( ref latticeBody, " \t}" );
			IOUtils.AddFunctionLine( ref latticeBody, " \telse" );
			IOUtils.AddFunctionLine( ref latticeBody, " \t{" );
			IOUtils.AddFunctionLine( ref latticeBody, " \t \toffset1 = offset3;" );
			IOUtils.AddFunctionLine( ref latticeBody, " \t \toffset3 = swapped;" );
			IOUtils.AddFunctionLine( ref latticeBody, " \t \tweights = weights.zyx;" );
			IOUtils.AddFunctionLine( ref latticeBody, " \t}" );
			IOUtils.AddFunctionLine( ref latticeBody, "}" );
			IOUtils.AddFunctionLine( ref latticeBody, "weights = pow( abs( weights ), contrast );" );
			IOUtils.AddFunctionLine( ref latticeBody, "weights /= weights.x + weights.y + weights.z;" );
			IOUtils.CloseFunctionBody( ref latticeBody );
			dataCollector.AddFunction( "POMStochasticLattice", latticeBody );
		}

		public override void ReadFromString( ref string[] nodeParams )
		{
			base.ReadFromString( ref nodeParams );
			m_selectedChannelInt = Convert.ToInt32( GetCurrentParam( ref nodeParams ) );
			//m_minSamples = Convert.ToInt32( GetCurrentParam( ref nodeParams ) );
			//m_maxSamples = Convert.ToInt32( GetCurrentParam( ref nodeParams ) );
			if( UIUtils.CurrentShaderVersion() < 15406 )
			{
				m_inlineMinSamples.IntValue = Convert.ToInt32( GetCurrentParam( ref nodeParams ) );
				m_inlineMaxSamples.IntValue = Convert.ToInt32( GetCurrentParam( ref nodeParams ) );
			}
			else
			{
				m_inlineMinSamples.ReadFromString( ref m_currentReadParamIdx, ref nodeParams );
				m_inlineMaxSamples.ReadFromString( ref m_currentReadParamIdx, ref nodeParams );
			}
			m_sidewallSteps = Convert.ToInt32( GetCurrentParam( ref nodeParams ) );
			m_defaultScale = Convert.ToSingle( GetCurrentParam( ref nodeParams ) );
			m_defaultRefPlane = Convert.ToSingle( GetCurrentParam( ref nodeParams ) );
			if ( UIUtils.CurrentShaderVersion() > 3001 )
			{
				m_clipEnds = Convert.ToBoolean( GetCurrentParam( ref nodeParams ) );
				string[] vector2Component = GetCurrentParam( ref nodeParams ).Split( IOUtils.VECTOR_SEPARATOR );
				if ( vector2Component.Length == 2 )
				{
					m_tiling.x = Convert.ToSingle( vector2Component[ 0 ] );
					m_tiling.y = Convert.ToSingle( vector2Component[ 1 ] );
				}
			}

			if ( UIUtils.CurrentShaderVersion() > 5005 )
			{
				m_useCurvature = Convert.ToBoolean( GetCurrentParam( ref nodeParams ) );
				m_CurvatureVector = IOUtils.StringToVector2( GetCurrentParam( ref nodeParams ) );
			}

			if( UIUtils.CurrentShaderVersion() > 13103 )
			{
				//if( UIUtils.CurrentShaderVersion() < 15307 )
				//{
				//	GetCurrentParam( ref nodeParams );
				//	//bool arrayIndexVisible = false;
				//	//arrayIndexVisible = Convert.ToBoolean( GetCurrentParam( ref nodeParams ) );
				//	//m_pomTexType = arrayIndexVisible ? POMTexTypes.TextureArray : POMTexTypes.Texture2D;
				//}
				//else
				//{
				//	GetCurrentParam( ref nodeParams );
				//	//m_pomTexType = (POMTexTypes)Enum.Parse( typeof(POMTexTypes), GetCurrentParam( ref nodeParams ) );
				//}
				if( UIUtils.CurrentShaderVersion() <= 18201 )
				{
					GetCurrentParam( ref nodeParams );
				}
				UpdateIndexPort();
			}

			// @diogo: no version gate, graphs without the field have the integer port count here
			if ( m_currentReadParamIdx < nodeParams.Length && Enum.IsDefined( typeof( POMTangentBasis ), nodeParams[ m_currentReadParamIdx ] ) )
			{
				m_tangentBasis = (POMTangentBasis)Enum.Parse( typeof( POMTangentBasis ), GetCurrentParam( ref nodeParams ) );
			}

			// @diogo: same sniffing, the port count that follows is never a boolean
			if ( m_currentReadParamIdx < nodeParams.Length && bool.TryParse( nodeParams[ m_currentReadParamIdx ], out bool invertHeight ) )
			{
				m_invertHeight = invertHeight;
				GetCurrentParam( ref nodeParams );
			}

			// @diogo: same sniffing; the contrast and the planar options are always written right after the mapping
			if ( m_currentReadParamIdx < nodeParams.Length && TryParseMapping( nodeParams[ m_currentReadParamIdx ], out POMMapping savedMapping, out bool legacyMapping ) )
			{
				GetCurrentParam( ref nodeParams );
				m_mapping = savedMapping;
				m_stochasticContrast = Convert.ToSingle( GetCurrentParam( ref nodeParams ) );
				if ( !legacyMapping )
				{
					m_planarSpace = ( POMPlanarSpace )Enum.Parse( typeof( POMPlanarSpace ), GetCurrentParam( ref nodeParams ) );
					m_defaultTiling = IOUtils.StringToVector2( GetCurrentParam( ref nodeParams ) );
					m_defaultFalloff = Convert.ToSingle( GetCurrentParam( ref nodeParams ) );
					m_planarProjection = ( POMPlanarProjection )Enum.Parse( typeof( POMPlanarProjection ), GetCurrentParam( ref nodeParams ) );
				}
			}

			// @diogo: same sniffing, written after the planar options
			if ( m_currentReadParamIdx < nodeParams.Length && bool.TryParse( nodeParams[ m_currentReadParamIdx ], out bool skipLowWeights ) )
			{
				m_skipLowWeights = skipLowWeights;
				GetCurrentParam( ref nodeParams );
			}

			// @diogo: same sniffing, written after Skip Low Weights; no earlier tail is a method name, and the
			// cone channel is always written right after it
			if ( m_currentReadParamIdx < nodeParams.Length && Enum.IsDefined( typeof( POMMethod ), nodeParams[ m_currentReadParamIdx ] ) )
			{
				m_method = ( POMMethod )Enum.Parse( typeof( POMMethod ), GetCurrentParam( ref nodeParams ) );
				m_coneChannelInt = Array.IndexOf( m_channelTypeVal, GetCurrentParam( ref nodeParams ) );
			}

			// @diogo: same sniffing, written after the cone channel; graphs saved without it keep View Angle, and no
			// earlier tail is a step count name. Steps per Pixel is always written right after it
			m_stepCount = POMStepCount.ViewAngle;
			if ( m_currentReadParamIdx < nodeParams.Length && Enum.IsDefined( typeof( POMStepCount ), nodeParams[ m_currentReadParamIdx ] ) )
			{
				m_stepCount = ( POMStepCount )Enum.Parse( typeof( POMStepCount ), GetCurrentParam( ref nodeParams ) );
				m_stepsPerPixel = Convert.ToSingle( GetCurrentParam( ref nodeParams ) );
			}

			UpdateSampler();
			//GeneratePOMfunction( string.Empty );
			UpdateMappingPorts();
			UpdateMethodPorts();
		}

		public override void ReadOutputDataFromString( ref string[] nodeParams )
		{
			base.ReadOutputDataFromString( ref nodeParams );

			// @diogo: the output types never change, so the saved ones are not trusted; a dev-cycle graph
			// misread its options and saved Out as FLOAT3, and this repairs it on load
			m_outputPorts[ 0 ].DataType = WirePortDataType.FLOAT2;
			m_outputPorts[ 1 ].DataType = WirePortDataType.FLOAT;
			m_outputPorts[ MappingOutput ].DataType = WirePortDataType.STRUCT;
		}

		public override void WriteToString( ref string nodeInfo, ref string connectionsInfo )
		{
			base.WriteToString( ref nodeInfo, ref connectionsInfo );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_selectedChannelInt );
			//IOUtils.AddFieldValueToString( ref nodeInfo, m_minSamples );
			//IOUtils.AddFieldValueToString( ref nodeInfo, m_maxSamples );
			m_inlineMinSamples.WriteToString( ref nodeInfo );
			m_inlineMaxSamples.WriteToString( ref nodeInfo );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_sidewallSteps );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_defaultScale );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_defaultRefPlane );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_clipEnds );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_tiling.x.ToString() + IOUtils.VECTOR_SEPARATOR + m_tiling.y.ToString() );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_useCurvature );
			IOUtils.AddFieldValueToString( ref nodeInfo, IOUtils.Vector2ToString( m_CurvatureVector ) );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_tangentBasis );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_invertHeight );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_mapping );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_stochasticContrast );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_planarSpace );
			IOUtils.AddFieldValueToString( ref nodeInfo, IOUtils.Vector2ToString( m_defaultTiling ) );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_defaultFalloff );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_planarProjection );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_skipLowWeights );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_method );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_channelTypeVal[ m_coneChannelInt ] );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_stepCount );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_stepsPerPixel );
			//IOUtils.AddFieldValueToString( ref nodeInfo, m_useTextureArray );
			//IOUtils.AddFieldValueToString( ref nodeInfo, true );
		}

		public override void Destroy()
		{
			base.Destroy();
			//Not calling m_texCoordsHelper.Destroy() on purpose so UIUtils does not incorrectly unregister stuff
			if( m_texCoordsHelper != null )
			{
				DestroyImmediate( m_texCoordsHelper );
				m_texCoordsHelper = null;
			}

			if ( m_texelSizeHelper != null )
			{
				DestroyImmediate( m_texelSizeHelper );
				m_texelSizeHelper = null;
			}


			m_uvPort = null;
			m_texPort = null;
			m_scalePort = null;
			m_pomUVPort = null;
		}
	}
}
