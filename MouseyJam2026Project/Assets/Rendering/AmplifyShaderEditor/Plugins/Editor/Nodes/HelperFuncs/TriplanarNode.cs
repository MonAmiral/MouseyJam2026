using UnityEngine;
using UnityEditor;

using System;
using System.Collections.Generic;
namespace AmplifyShaderEditor
{
	[Serializable]
	[NodeAttributes( "Triplanar Sample", "Textures", "Triplanar Mapping", tags: "Biplanar" )]
	public sealed class TriplanarNode : ParentNode
	{
		[SerializeField]
		private string m_uniqueName;

		private bool m_editPropertyNameMode = false;
		[SerializeField]
		private string m_propertyInspectorName = "Triplanar Sample";

		private enum TriplanarType { Spherical, Cylindrical }

		[SerializeField]
		private TriplanarType m_selectedTriplanarType = TriplanarType.Spherical;

		private enum TriplanarSpace { Object, World }

		[SerializeField]
		private TriplanarSpace m_selectedTriplanarSpace = TriplanarSpace.World;

		[SerializeField]
		private bool m_normalCorrection = false;

		[SerializeField]
		private ViewSpace m_normalSpace = ViewSpace.Tangent;

		private enum TriplanarProjection { Triplanar, Biplanar, Custom }

		[SerializeField]
		private TriplanarProjection m_projection = TriplanarProjection.Triplanar;

		[SerializeField]
		private bool m_skipLowWeights = false;

		private readonly GUIContent m_projectionContent = new GUIContent( "Projection", "Triplanar blends three projections. Biplanar keeps the two most aligned with the surface: one fewer fetch per texture, with a sharper blend, using gradient sampling. Custom takes the UVs, weights and projection from a Triplanar Coords struct, such as the Coords output of Parallax Occlusion Mapping, including its normal and space." );
		private readonly GUIContent m_skipLowWeightsContent = new GUIContent( "Skip Low Weights", "Branches around each projection's fetch and skips it when its blend weight is zero. Cuts fetches where one projection dominates, at the cost of gradient sampling and a branch." );
		private readonly GUIContent m_nameContent = new GUIContent( "Name", "Title shown on the node." );
		private readonly GUIContent m_mappingContent = new GUIContent( "Mapping", "Spherical projects one texture along all three axes. Cylindrical takes separate Top, Middle and Bottom textures: Top and Bottom on the Y projection by facing, Middle on the X and Z sides." );
		private readonly GUIContent m_spaceContent = new GUIContent( "Space", "Space the projection and its blend weights are computed in. World keeps the texture fixed in the world; Object makes it follow the object's transform." );
		private readonly GUIContent m_normalMapContent = new GUIContent( "Normal Map", "Treats the textures as normal maps: each projection is unpacked and reoriented to the surface, and the node outputs the blended normal instead of a color." );
		private readonly GUIContent m_outputNormalSpaceContent = new GUIContent( "Output Normal Space", "Space of the output normal: Tangent for a material's Normal input, World for use in world space." );

		private const string TriplanarCoordsGUID = "730e4f579a19485aa3748cce7a47f075";
		private const string MissingMappingStructError = "Triplanar Sample cannot find the TriplanarCoords struct asset its Coords input takes.";
		private const string MappingStructClashError = "Struct type {0} is already declared in this shader with a different field list.";
		private const string MappingUnconnectedWarning = "Triplanar Sample in Custom projection needs its Coords input connected.";
		private const string NonStructMappingError = "Triplanar Sample Coords input is wired to a value that is not a struct.";
		private const string MismatchedMappingError = "Triplanar Sample Coords input expects '{0}' but is wired to '{1}'.";

		private AmplifyShaderStruct m_mappingStruct;

		[SerializeField]
		private TexturePropertyNode m_topTexture;
		[SerializeField]
		private TexturePropertyNode m_midTexture;
		[SerializeField]
		private TexturePropertyNode m_botTexture;

		bool m_texturesInitialize = false;

		[SerializeField]
		private string m_tempTopInspectorName = string.Empty;
		[SerializeField]
		private string m_tempTopName = string.Empty;
		private TexturePropertyValues m_tempTopDefaultValue = TexturePropertyValues.white;
		private int m_tempTopOrderIndex = -1;
		private Texture2D m_tempTopDefaultTexture = null;

		private string m_tempMidInspectorName = string.Empty;
		private string m_tempMidName = string.Empty;
		private TexturePropertyValues m_tempMidDefaultValue = TexturePropertyValues.white;
		private int m_tempMidOrderIndex = -1;
		private Texture2D m_tempMidDefaultTexture = null;

		private string m_tempBotInspectorName = string.Empty;
		private string m_tempBotName = string.Empty;
		private TexturePropertyValues m_tempBotDefaultValue = TexturePropertyValues.white;
		private int m_tempBotOrderIndex = -1;
		private Texture2D m_tempBotDefaultTexture = null;

		private bool m_topTextureFoldout = true;
		private bool m_midTextureFoldout = true;
		private bool m_botTextureFoldout = true;

		private InputPort m_topTexPort;
		private InputPort m_midTexPort;
		private InputPort m_botTexPort;
		private InputPort m_tilingPort;
		private InputPort m_falloffPort;
		private InputPort m_topIndexPort;
		private InputPort m_midIndexPort;
		private InputPort m_botIndexPort;
		private InputPort m_scalePort;
		private InputPort m_posPort;
		private InputPort m_ssPort;
		private InputPort m_mappingPort;

		private Vector4Node m_topTexSTHelper;
		private Vector4Node m_midTexSTHelper;
		private Vector4Node m_botTexSTHelper;


		private readonly string m_functionCall = "{0}{1}( {2} )";
		private readonly string m_functionHeader = "inline {0} {1}{2}( {3}float3 worldPos, float3 worldNormal, float falloff, float2 tiling, float3 normalScale, float3 index )";

		private readonly List<string> m_functionSamplingBodyProj = new List<string>() {
			"float3 projNormal = ( pow( max( abs( worldNormal ), 1e-5 ), falloff ) );",// @diogo: 1e-5 keeps falloff 0 from hitting pow(0, 0), which is NaN
			"projNormal /= ( projNormal.x + projNormal.y + projNormal.z ) + 0.00001;",// 0.00001 is to prevent division by 0
			"float3 nsign = sign( worldNormal );"
		};

		private readonly List<string> m_functionSamplingBodyNegProj = new List<string>() {
			"float negProjNormalY = max( 0, projNormal.y * -nsign.y );",
			"projNormal.y = max( 0, projNormal.y * nsign.y );"
		};

		// Amount Skip Low Weights cuts from every Triplanar blend weight, 1/512.
		private const string SkipThreshold = "0.001953125";

		private readonly List<string> m_functionSamplingBodySkipSphere = new List<string>() {
			"projNormal = max( projNormal - " + SkipThreshold + ", 0 );",
			"projNormal /= max( projNormal.x + projNormal.y + projNormal.z, 1e-5 );"
		};

		private readonly List<string> m_functionSamplingBodySkipCylinder = new List<string>() {
			"projNormal = max( projNormal - " + SkipThreshold + ", 0 );",
			"negProjNormalY = max( negProjNormalY - " + SkipThreshold + ", 0 );",
			"float skipSum = max( projNormal.x + projNormal.y + negProjNormalY + projNormal.z, 1e-5 );",
			"projNormal /= skipSum;",
			"negProjNormalY /= skipSum;"
		};

		private readonly List<string> m_functionSamplingBodySignsSphere = new List<string>() {
			"xNorm.xyz  = half3( {0}( xNorm{1} ).xy * float2(  nsign.x, 1.0 ) + worldNormal.zy, worldNormal.x ).zyx;",
			"yNorm.xyz  = half3( {0}( yNorm{1} ).xy * float2(  nsign.y, 1.0 ) + worldNormal.xz, worldNormal.y ).xzy;",
			"zNorm.xyz  = half3( {0}( zNorm{1} ).xy * float2( -nsign.z, 1.0 ) + worldNormal.xy, worldNormal.z ).xyz;"
		};

		private readonly List<string> m_functionSamplingBodySignsSphereScale = new List<string>() {
			"xNorm.xyz  = half3( {0}( xNorm, normalScale.y ).xy * float2(  nsign.x, 1.0 ) + worldNormal.zy, worldNormal.x ).zyx;",
			"yNorm.xyz  = half3( {0}( yNorm, normalScale.x ).xy * float2(  nsign.y, 1.0 ) + worldNormal.xz, worldNormal.y ).xzy;",
			"zNorm.xyz  = half3( {0}( zNorm, normalScale.y ).xy * float2( -nsign.z, 1.0 ) + worldNormal.xy, worldNormal.z ).xyz;"
		};

		private readonly List<string> m_functionSamplingBodySignsCylinder = new List<string>() {
			"yNormN.xyz = half3( {0}( yNormN {1}).xy * float2( nsign.y, 1.0 ) + worldNormal.xz, worldNormal.y ).xzy;"
		};

		private readonly List<string> m_functionSamplingBodySignsCylinderScale = new List<string>() {
			"yNormN.xyz = half3( {0}( yNormN, normalScale.z ).xy * float2( nsign.y, 1.0 ) + worldNormal.xz, worldNormal.y ).xzy;"
		};

		private readonly List<string> m_functionSamplingBodyReturnSphereNormalize = new List<string>() {
			"return normalize( xNorm.xyz * projNormal.x + yNorm.xyz * projNormal.y + zNorm.xyz * projNormal.z );"
		};

		private readonly List<string> m_functionSamplingBodyReturnCylinderNormalize = new List<string>() {
			"return normalize( xNorm.xyz * projNormal.x + yNorm.xyz * projNormal.y + yNormN.xyz * negProjNormalY + zNorm.xyz * projNormal.z );"
		};

		// @diogo: Skip can zero every weight where the normal is constant zero (Surface Meta pass), so normalize would divide by zero
		private readonly List<string> m_functionSamplingBodyReturnSphereSkipNormalize = new List<string>() {
			"float3 blendedNormal = xNorm.xyz * projNormal.x + yNorm.xyz * projNormal.y + zNorm.xyz * projNormal.z;",
			"return blendedNormal * rsqrt( max( dot( blendedNormal, blendedNormal ), 1e-12 ) );"
		};

		private readonly List<string> m_functionSamplingBodyReturnCylinderSkipNormalize = new List<string>() {
			"float3 blendedNormal = xNorm.xyz * projNormal.x + yNorm.xyz * projNormal.y + yNormN.xyz * negProjNormalY + zNorm.xyz * projNormal.z;",
			"return blendedNormal * rsqrt( max( dot( blendedNormal, blendedNormal ), 1e-12 ) );"
		};

		private readonly List<string> m_functionSamplingBodyReturnSphere = new List<string>() {
			"return xNorm * projNormal.x + yNorm * projNormal.y + zNorm * projNormal.z;"
		};

		private readonly List<string> m_functionSamplingBodyReturnCylinder = new List<string>() {
			"return xNorm * projNormal.x + yNorm * projNormal.y + yNormN * negProjNormalY + zNorm * projNormal.z;"
		};

		private Rect m_allPicker;
		private Rect m_startPicker;
		private Rect m_pickerButton;
		private bool m_editing;

		void ConvertListTo( MasterNodeDataCollector dataCollector, bool scaleInfo, List<string> original, List<string> dest )
		{
			int count = original.Count;
			string scale = string.Empty;
			string func = string.Empty;
			bool applyScale = false;
			if( dataCollector.IsTemplate && dataCollector.IsSRP )
			{
				func = "UnpackNormalScale";
				if( !scaleInfo )
				{
					scale = " , 1.0";
					applyScale = true;
				}
			}
			else
			{
				func = scaleInfo ? "UnpackScaleNormal" : "UnpackNormal";
				applyScale = !scaleInfo;
			}

			for( int i = 0; i < count; i++ )
			{
				if( applyScale )
					dest.Add( string.Format( original[ i ], func, scale ) );
				else
					dest.Add( string.Format( original[ i ], func ) );
			}
		}

		// The struct the Coords input takes, or null while its asset cannot be found.
		private StructDefinitionData MappingDefinition
		{
			get
			{
				if ( m_mappingStruct == null )
				{
					m_mappingStruct = AssetDatabase.LoadAssetAtPath<AmplifyShaderStruct>( AssetDatabase.GUIDToAssetPath( TriplanarCoordsGUID ) );
				}
				return ( m_mappingStruct != null ) ? m_mappingStruct.Definition : null;
			}
		}

		protected override void CommonInit( int uniqueId )
		{
			base.CommonInit( uniqueId );
			AddInputPort( WirePortDataType.SAMPLER2D, false, "Top", -1, MasterNodePortCategory.Fragment, 0 );
			m_inputPorts[ 0 ].CreatePortRestrictions( WirePortDataType.SAMPLER2D, WirePortDataType.SAMPLER2DARRAY );
			AddInputPort( WirePortDataType.FLOAT, false, "Top Index", -1, MasterNodePortCategory.Fragment, 5 );
			AddInputPort( WirePortDataType.SAMPLER2D, false, "Middle", -1, MasterNodePortCategory.Fragment, 1 );
			m_inputPorts[ 2 ].CreatePortRestrictions( WirePortDataType.SAMPLER2D, WirePortDataType.SAMPLER2DARRAY );
			AddInputPort( WirePortDataType.FLOAT, false, "Mid Index", -1, MasterNodePortCategory.Fragment, 6 );
			AddInputPort( WirePortDataType.SAMPLER2D, false, "Bottom", -1, MasterNodePortCategory.Fragment, 2 );
			m_inputPorts[ 4 ].CreatePortRestrictions( WirePortDataType.SAMPLER2D, WirePortDataType.SAMPLER2DARRAY );
			AddInputPort( WirePortDataType.FLOAT, false, "Bot Index", -1, MasterNodePortCategory.Fragment, 7 );
			AddInputPort( WirePortDataType.FLOAT3, false, "Pos", -1, MasterNodePortCategory.Fragment, 9 );
			AddInputPort( WirePortDataType.FLOAT3, false, "Scale", -1, MasterNodePortCategory.Fragment, 8 );
			AddInputPort( WirePortDataType.FLOAT2, false, "Tiling", -1, MasterNodePortCategory.Fragment, 3 );
			AddInputPort( WirePortDataType.FLOAT, false, "Falloff", -1, MasterNodePortCategory.Fragment, 4 );
			AddInputPort( WirePortDataType.SAMPLERSTATE, false, "SS", -1, MasterNodePortCategory.Fragment, 10 );
			m_inputPorts[ 10 ].CreatePortRestrictions( WirePortDataType.SAMPLERSTATE );
			AddInputPort( WirePortDataType.STRUCT, false, "Coords", -1, MasterNodePortCategory.Fragment, 11 );
			m_inputPorts[ 11 ].CreatePortRestrictions( WirePortDataType.STRUCT, WirePortDataType.OBJECT );
			AddOutputColorPorts( "RGBA" );
			m_useInternalPortData = true;
			m_topTexPort = InputPorts[ 0 ];
			m_topIndexPort = InputPorts[ 1 ];
			m_midTexPort = InputPorts[ 2 ];
			m_midIndexPort = InputPorts[ 3 ];
			m_botTexPort = InputPorts[ 4 ];
			m_botIndexPort = InputPorts[ 5 ];
			m_posPort = InputPorts[ 6 ];
			m_scalePort = InputPorts[ 7 ];
			m_tilingPort = InputPorts[ 8 ];
			m_falloffPort = InputPorts[ 9 ];
			m_ssPort = InputPorts[ 10 ];
			m_mappingPort = InputPorts[ 11 ];

			m_mappingPort.Visible = false;
			m_scalePort.Visible = false;
			m_scalePort.Vector3InternalData = Vector3.one;
			m_tilingPort.FloatInternalData = 1;
			m_tilingPort.Vector2InternalData = Vector2.one;
			m_topIndexPort.FloatInternalData = 1;
			m_falloffPort.FloatInternalData = 1;
			m_topIndexPort.Visible = false;
			m_selectedLocation = PreviewLocation.TopCenter;
			m_marginPreviewLeft = 43;
			m_drawPreviewAsSphere = true;
			m_drawPreviewExpander = false;
			m_drawPreview = true;
			m_showPreview = true;
			m_autoDrawInternalPortData = false;
			m_textLabelWidth = 125;
			//m_propertyInspectorName = "Triplanar Sample";
			m_previewShaderGUID = "8723015ec59743143aadfbe480e34391";
		}

		public void ReadPropertiesData()
		{
			// Top
			if( UIUtils.IsUniformNameAvailable( m_tempTopName ) )
			{
				UIUtils.ReleaseUniformName( UniqueId, m_topTexture.PropertyName );
				if( !string.IsNullOrEmpty( m_tempTopInspectorName ) )
				{
					m_topTexture.SetInspectorName( m_tempTopInspectorName );
				}
				if( !string.IsNullOrEmpty( m_tempTopName ) )
					m_topTexture.SetPropertyName( m_tempTopName );
				UIUtils.RegisterUniformName( UniqueId, m_topTexture.PropertyName );
			}
			m_topTexture.DefaultTextureValue = m_tempTopDefaultValue;
			m_topTexture.OrderIndex = m_tempTopOrderIndex;
			m_topTexture.DefaultValue = m_tempTopDefaultTexture;
			//m_topTexture.SetMaterialMode( UIUtils.CurrentWindow.CurrentGraph.CurrentMaterial, true );

			// Mid
			if( UIUtils.IsUniformNameAvailable( m_tempMidName ) )
			{
				UIUtils.ReleaseUniformName( UniqueId, m_midTexture.PropertyName );
				if( !string.IsNullOrEmpty( m_tempMidInspectorName ) )
					m_midTexture.SetInspectorName( m_tempMidInspectorName );
				if( !string.IsNullOrEmpty( m_tempMidName ) )
					m_midTexture.SetPropertyName( m_tempMidName );
				UIUtils.RegisterUniformName( UniqueId, m_midTexture.PropertyName );
			}
			m_midTexture.DefaultTextureValue = m_tempMidDefaultValue;
			m_midTexture.OrderIndex = m_tempMidOrderIndex;
			m_midTexture.DefaultValue = m_tempMidDefaultTexture;

			// Bot
			if( UIUtils.IsUniformNameAvailable( m_tempBotName ) )
			{
				UIUtils.ReleaseUniformName( UniqueId, m_botTexture.PropertyName );
				if( !string.IsNullOrEmpty( m_tempBotInspectorName ) )
					m_botTexture.SetInspectorName( m_tempBotInspectorName );
				if( !string.IsNullOrEmpty( m_tempBotName ) )
					m_botTexture.SetPropertyName( m_tempBotName );
				UIUtils.RegisterUniformName( UniqueId, m_botTexture.PropertyName );
			}
			m_botTexture.DefaultTextureValue = m_tempBotDefaultValue;
			m_botTexture.OrderIndex = m_tempBotOrderIndex;
			m_botTexture.DefaultValue = m_tempBotDefaultTexture;
		}

		public override void SetMaterialMode( Material mat, bool fetchMaterialValues )
		{
			base.SetMaterialMode( mat, fetchMaterialValues );

			if( !m_texturesInitialize )
				return;

			m_topTexture.SetMaterialMode( mat, fetchMaterialValues );
			m_midTexture.SetMaterialMode( mat, fetchMaterialValues );
			m_botTexture.SetMaterialMode( mat, fetchMaterialValues );
		}

		public void Init()
		{
			if( m_texturesInitialize )
				return;
			else
				m_texturesInitialize = true;

			// Top
			if( m_topTexture == null )
			{
				m_topTexture = ScriptableObject.CreateInstance<TexturePropertyNode>();
			}
			m_topTexture.ContainerGraph = ContainerGraph;
			m_topTexture.CustomPrefix = "Top Texture ";
			m_topTexture.UniqueId = UniqueId;
			m_topTexture.DrawAutocast = false;
			m_topTexture.CurrentParameterType = PropertyType.Property;

			// Mid
			if( m_midTexture == null )
			{
				m_midTexture = ScriptableObject.CreateInstance<TexturePropertyNode>();
			}
			m_midTexture.ContainerGraph = ContainerGraph;
			m_midTexture.CustomPrefix = "Mid Texture ";
			m_midTexture.UniqueId = UniqueId;
			m_midTexture.DrawAutocast = false;
			m_midTexture.CurrentParameterType = PropertyType.Property;

			// Bot
			if( m_botTexture == null )
			{
				m_botTexture = ScriptableObject.CreateInstance<TexturePropertyNode>();
			}
			m_botTexture.ContainerGraph = ContainerGraph;
			m_botTexture.CustomPrefix = "Bot Texture ";
			m_botTexture.UniqueId = UniqueId;
			m_botTexture.DrawAutocast = false;
			m_botTexture.CurrentParameterType = PropertyType.Property;

			if( m_materialMode )
				SetDelayedMaterialMode( ContainerGraph.CurrentMaterial );

			if( m_nodeAttribs != null )
				m_uniqueName = m_nodeAttribs.Name + UniqueId;

			ConfigurePorts();

			ReRegisterPorts();
		}

		public override void Destroy()
		{
			base.Destroy();

			//Not calling m_texCoordsHelper.Destroy() on purpose so UIUtils does not incorrectly unregister stuff
			if( m_topTexSTHelper != null )
			{
				DestroyImmediate( m_topTexSTHelper );
				m_topTexSTHelper = null;
			}
			if( m_midTexSTHelper != null )
			{
				DestroyImmediate( m_midTexSTHelper );
				m_midTexSTHelper = null;
			}
			if( m_botTexSTHelper != null )
			{
				DestroyImmediate( m_botTexSTHelper );
				m_botTexSTHelper = null;
			}

			//UIUtils.UnregisterPropertyNode( m_topTexture );
			//UIUtils.UnregisterTexturePropertyNode( m_topTexture );

			//UIUtils.UnregisterPropertyNode( m_midTexture );
			//UIUtils.UnregisterTexturePropertyNode( m_midTexture );

			//UIUtils.UnregisterPropertyNode( m_botTexture );
			//UIUtils.UnregisterTexturePropertyNode( m_botTexture );
			if( m_topTexture != null )
				m_topTexture.Destroy();
			m_topTexture = null;
			if( m_midTexture != null )
				m_midTexture.Destroy();
			m_midTexture = null;
			if( m_botTexture != null )
				m_botTexture.Destroy();
			m_botTexture = null;

			m_tempTopDefaultTexture = null;
			m_tempMidDefaultTexture = null;
			m_tempBotDefaultTexture = null;

			m_topTexPort = null;
			m_midTexPort = null;
			m_botTexPort = null;
			m_tilingPort = null;
			m_falloffPort = null;
			m_topIndexPort = null;
			m_midIndexPort = null;
			m_botIndexPort = null;
			m_ssPort = null;
		}

		public override void SetPreviewInputs()
		{
			base.SetPreviewInputs();
			if( m_topTexture == null )
				return;


			if( m_topTexPort.IsConnected )
			{
				PreviewMaterial.SetTexture( "_A", m_topTexPort.InputPreviewTexture2D( ContainerGraph, ASEPreviewSlices.ReferenceScratchIndex ) );
			}
			else
			{
				PreviewMaterial.SetTexture( "_A", m_topTexture.Value );
			}
			if( m_selectedTriplanarType == TriplanarType.Cylindrical && m_midTexture != null )
			{
				if( m_midTexPort.IsConnected )
					PreviewMaterial.SetTexture( "_B", m_midTexPort.InputPreviewTexture2D( ContainerGraph, ASEPreviewSlices.ReferenceScratchIndex + 1 ) );
				else
					PreviewMaterial.SetTexture( "_B", m_midTexture.Value );
				if( m_botTexPort.IsConnected )
					PreviewMaterial.SetTexture( "_C", m_botTexPort.InputPreviewTexture2D( ContainerGraph, ASEPreviewSlices.ReferenceScratchIndex + 2 ) );
				else
					PreviewMaterial.SetTexture( "_C", m_botTexture.Value );
			}

			PreviewMaterial.SetFloat( "_IsNormal", ( m_normalCorrection ? 1 : 0 ) );
			PreviewMaterial.SetFloat( "_IsTangent", ( m_normalSpace == ViewSpace.Tangent ? 1 : 0 ) );
			PreviewMaterial.SetFloat( "_IsSpherical", ( m_selectedTriplanarType == TriplanarType.Spherical ? 1 : 0 ) );
			PreviewMaterial.SetFloat( "_IsBiplanar", ( m_projection == TriplanarProjection.Biplanar ? 1 : 0 ) );
		}

		public override void OnInputPortConnected( int portId, int otherNodeId, int otherPortId, bool activateNode = true )
		{
			base.OnInputPortConnected( portId, otherNodeId, otherPortId, activateNode );
			if( portId == 0 )
				m_topTexPort.MatchPortToConnection();

			if( portId == 1 )
				m_midTexPort.MatchPortToConnection();

			if( portId == 2 )
				m_botTexPort.MatchPortToConnection();

			if( m_texturesInitialize )
				ReRegisterPorts();

			ConfigurePorts();
		}

		public override void OnInputPortDisconnected( int portId )
		{
			base.OnInputPortDisconnected( portId );
			if( m_texturesInitialize )
				ReRegisterPorts();
		}

		public override void OnConnectedOutputNodeChanges( int portId, int otherNodeId, int otherPortId, string name, WirePortDataType type )
		{
			base.OnConnectedOutputNodeChanges( portId, otherNodeId, otherPortId, name, type );
			if( portId == 0 )
			{
				if( !m_topTexPort.CheckValidType( type ) )
				{
					m_topTexPort.FullDeleteConnections();
					UIUtils.ShowMessage( UniqueId, "Triplanar Sample node only accepts SAMPLER2D and SAMPLER2DARRAY input types.\nTexture Object connected changed to " + type + ", connection was lost, please review and update accordingly.", MessageSeverity.Warning );
				}
				else
				{
					m_topTexPort.MatchPortToConnection();
				}
			}

			if( portId == 1 )
			{
				if( !m_midTexPort.CheckValidType( type ) )
				{
					m_midTexPort.FullDeleteConnections();
					UIUtils.ShowMessage( UniqueId, "Triplanar Sample node only accepts SAMPLER2D and SAMPLER2DARRAY input types.\nTexture Object connected changed to " + type + ", connection was lost, please review and update accordingly.", MessageSeverity.Warning );
				}
				else
				{
					m_midTexPort.MatchPortToConnection();
				}
			}

			if( portId == 2 )
			{
				if( !m_botTexPort.CheckValidType( type ) )
				{
					m_botTexPort.FullDeleteConnections();
					UIUtils.ShowMessage( UniqueId, "Triplanar Sample node only accepts SAMPLER2D and SAMPLER2DARRAY input types.\nTexture Object connected changed to " + type + ", connection was lost, please review and update accordingly.", MessageSeverity.Warning );
				}
				else
				{
					m_botTexPort.MatchPortToConnection();
				}
			}

			if( m_texturesInitialize )
				ReRegisterPorts();

			ConfigurePorts();
		}

		public void ReRegisterPorts()
		{
			if( m_topTexPort.IsConnected )
			{
				UIUtils.UnregisterPropertyNode( m_topTexture );
				UIUtils.UnregisterTexturePropertyNode( m_topTexture );
			}
			else if( m_topTexPort.Visible )
			{
				UIUtils.RegisterPropertyNode( m_topTexture );
				UIUtils.RegisterTexturePropertyNode( m_topTexture );
			}

			if( m_midTexPort.IsConnected || m_selectedTriplanarType == TriplanarType.Spherical )
			{
				UIUtils.UnregisterPropertyNode( m_midTexture );
				UIUtils.UnregisterTexturePropertyNode( m_midTexture );
			}
			else if( m_midTexPort.Visible && m_selectedTriplanarType == TriplanarType.Cylindrical )
			{
				UIUtils.RegisterPropertyNode( m_midTexture );
				UIUtils.RegisterTexturePropertyNode( m_midTexture );
			}

			if( m_botTexPort.IsConnected || m_selectedTriplanarType == TriplanarType.Spherical )
			{
				UIUtils.UnregisterPropertyNode( m_botTexture );
				UIUtils.UnregisterTexturePropertyNode( m_botTexture );
			}
			else if( m_botTexPort.Visible && m_selectedTriplanarType == TriplanarType.Cylindrical )
			{
				UIUtils.RegisterPropertyNode( m_botTexture );
				UIUtils.RegisterTexturePropertyNode( m_botTexture );
			}
		}

		public void ConfigurePorts()
		{
			switch( m_selectedTriplanarType )
			{
				case TriplanarType.Spherical:
				m_topTexPort.Name = "Tex";
				m_midTexPort.Visible = false;
				m_botTexPort.Visible = false;
				m_scalePort.ChangeType( WirePortDataType.FLOAT, false );
				break;
				case TriplanarType.Cylindrical:
				m_topTexPort.Name = "Top";
				m_midTexPort.Visible = true;
				m_botTexPort.Visible = true;
				m_scalePort.ChangeType( WirePortDataType.FLOAT3, false );
				break;
			}

			if( m_normalCorrection )
			{
				m_outputPorts[ 0 ].ChangeProperties( "XYZ", WirePortDataType.FLOAT3, false );
				m_outputPorts[ 1 ].ChangeProperties( "X", WirePortDataType.FLOAT, false );
				m_outputPorts[ 2 ].ChangeProperties( "Y", WirePortDataType.FLOAT, false );
				m_outputPorts[ 3 ].ChangeProperties( "Z", WirePortDataType.FLOAT, false );

				m_outputPorts[ 4 ].Visible = false;

				m_scalePort.Visible = true;
			}
			else
			{
				m_outputPorts[ 0 ].ChangeProperties( "RGBA", WirePortDataType.FLOAT4, false );
				m_outputPorts[ 1 ].ChangeProperties( "R", WirePortDataType.FLOAT, false );
				m_outputPorts[ 2 ].ChangeProperties( "G", WirePortDataType.FLOAT, false );
				m_outputPorts[ 3 ].ChangeProperties( "B", WirePortDataType.FLOAT, false );
				m_outputPorts[ 4 ].ChangeProperties( "A", WirePortDataType.FLOAT, false );

				m_outputPorts[ 4 ].Visible = true;

				m_scalePort.Visible = false;
			}

			if( m_topTexPort.DataType == WirePortDataType.SAMPLER2DARRAY )
				m_topIndexPort.Visible = true;
			else
				m_topIndexPort.Visible = false;

			if( m_midTexPort.DataType == WirePortDataType.SAMPLER2DARRAY && m_selectedTriplanarType == TriplanarType.Cylindrical )
				m_midIndexPort.Visible = true;
			else
				m_midIndexPort.Visible = false;

			if( m_botTexPort.DataType == WirePortDataType.SAMPLER2DARRAY && m_selectedTriplanarType == TriplanarType.Cylindrical )
				m_botIndexPort.Visible = true;
			else
				m_botIndexPort.Visible = false;

			if( m_selectedTriplanarSpace == TriplanarSpace.World )
				m_posPort.Name = "World Pos";
			else
				m_posPort.Name = "Local Pos";

			bool isCustom = ( m_projection == TriplanarProjection.Custom );
			m_posPort.Visible = !isCustom;
			m_tilingPort.Visible = !isCustom;
			m_falloffPort.Visible = !isCustom;

			StructDefinitionData mappingDefinition = MappingDefinition;
			m_mappingPort.ChangeType( WirePortDataType.STRUCT, ( mappingDefinition != null ) ? mappingDefinition.CodeName : string.Empty, false );
			m_mappingPort.Visible = isCustom;

			m_outputPorts[ 0 ].DirtyLabelSize = true;
			m_sizeIsDirty = true;
		}

		public override void PropagateNodeData( NodeData nodeData, ref MasterNodeDataCollector dataCollector )
		{
			base.PropagateNodeData( nodeData, ref dataCollector );
			dataCollector.DirtyNormal = true;
		}

		public override void DrawProperties()
		{
			base.DrawProperties();
			NodeUtils.DrawPropertyGroup( ref m_propertiesFoldout, "Parameters", DrawMainOptions );
			DrawInternalDataGroup();
			if( m_selectedTriplanarType == TriplanarType.Spherical && !m_topTexPort.IsConnected )
				NodeUtils.DrawPropertyGroup( ref m_topTextureFoldout, "Texture", DrawTopTextureOptions );
			else if( !m_topTexPort.IsConnected )
				NodeUtils.DrawPropertyGroup( ref m_topTextureFoldout, "Top Texture", DrawTopTextureOptions );

			if( m_selectedTriplanarType == TriplanarType.Cylindrical )
			{
				if( !m_midTexPort.IsConnected )
					NodeUtils.DrawPropertyGroup( ref m_midTextureFoldout, "Middle Texture", DrawMidTextureOptions );
				if( !m_botTexPort.IsConnected )
					NodeUtils.DrawPropertyGroup( ref m_botTextureFoldout, "Bottom Texture", DrawBotTextureOptions );
			}
		}

		void DrawMainOptions()
		{
			EditorGUI.BeginChangeCheck();
			m_propertyInspectorName = EditorGUILayoutTextField( m_nameContent, m_propertyInspectorName );

			m_selectedTriplanarType = (TriplanarType)EditorGUILayoutEnumPopup( m_mappingContent, m_selectedTriplanarType );

			if ( m_projection != TriplanarProjection.Custom )
			{
				m_selectedTriplanarSpace = (TriplanarSpace)EditorGUILayoutEnumPopup( m_spaceContent, m_selectedTriplanarSpace );
			}

			m_projection = (TriplanarProjection)EditorGUILayoutEnumPopup( m_projectionContent, m_projection );

			m_skipLowWeights = EditorGUILayoutToggle( m_skipLowWeightsContent, m_skipLowWeights );

			m_normalCorrection = EditorGUILayoutToggle( m_normalMapContent, m_normalCorrection );

			if( m_normalCorrection )
				m_normalSpace = (ViewSpace)EditorGUILayoutEnumPopup( m_outputNormalSpaceContent, m_normalSpace );

			if( EditorGUI.EndChangeCheck() )
			{
				SetTitleText( m_propertyInspectorName );
				UpdateProjectionSubtitle();
				ConfigurePorts();
				ReRegisterPorts();
			}
		}

		private void UpdateProjectionSubtitle()
		{
			if ( m_projection == TriplanarProjection.Biplanar )
			{
				SetAdditonalTitleText( string.Format( Constants.SubTitleModeFormatStr, "Biplanar" ) );
			}
			else if ( m_projection == TriplanarProjection.Custom )
			{
				SetAdditonalTitleText( string.Format( Constants.SubTitleModeFormatStr, "Custom" ) );
			}
			else
			{
				SetAdditonalTitleText( string.Empty );
			}
		}

		void DrawTopTextureOptions()
		{
			EditorGUI.BeginChangeCheck();
			m_topTexture.ShowPropertyInspectorNameGUI();
			m_topTexture.ShowPropertyNameGUI( true );
			m_topTexture.ShowToolbar();
			if( EditorGUI.EndChangeCheck() )
			{
				m_topTexture.BeginPropertyFromInspectorCheck();
				if( m_materialMode )
					m_requireMaterialUpdate = true;
			}

			m_topTexture.CheckPropertyFromInspector();
		}

		void DrawMidTextureOptions()
		{
			if( m_midTexture == null )
				return;

			EditorGUI.BeginChangeCheck();
			m_midTexture.ShowPropertyInspectorNameGUI();
			m_midTexture.ShowPropertyNameGUI( true );
			m_midTexture.ShowToolbar();
			if( EditorGUI.EndChangeCheck() )
			{
				m_midTexture.BeginPropertyFromInspectorCheck();
				if( m_materialMode )
					m_requireMaterialUpdate = true;
			}

			m_midTexture.CheckPropertyFromInspector();
		}

		void DrawBotTextureOptions()
		{
			if( m_botTexture == null )
				return;

			EditorGUI.BeginChangeCheck();
			m_botTexture.ShowPropertyInspectorNameGUI();
			m_botTexture.ShowPropertyNameGUI( true );
			m_botTexture.ShowToolbar();
			if( EditorGUI.EndChangeCheck() )
			{
				m_botTexture.BeginPropertyFromInspectorCheck();
				if( m_materialMode )
					m_requireMaterialUpdate = true;
			}

			m_botTexture.CheckPropertyFromInspector();
		}

		public override void OnEnable()
		{
			base.OnEnable();
			//if( !m_afterDeserialize )
			//Init(); //Generate texture properties
			//else
			//m_afterDeserialize = false;

			//if( m_topTexture != null )
			//	m_topTexture.ReRegisterName = true;

			//if( m_selectedTriplanarType == TriplanarType.Cylindrical )
			//{
			//	if( m_midTexture != null )
			//		m_midTexture.ReRegisterName = true;

			//	if( m_botTexture != null )
			//		m_botTexture.ReRegisterName = true;
			//}
		}

		//bool m_afterDeserialize = false;

		//public override void OnAfterDeserialize()
		//{
		//	base.OnAfterDeserialize();
		//	m_afterDeserialize = true;
		//}


		public override void OnNodeLogicUpdate( DrawInfo drawInfo )
		{
			base.OnNodeLogicUpdate( drawInfo );

			Init();

			if( m_topTexture.ReRegisterName )
			{
				m_topTexture.ReRegisterName = false;
				UIUtils.RegisterUniformName( UniqueId, m_topTexture.PropertyName );
			}

			m_topTexture.CheckDelayedDirtyProperty();
			m_topTexture.CheckPropertyFromInspector();
			m_topTexture.CheckDuplicateProperty();

			if( m_selectedTriplanarType == TriplanarType.Cylindrical )
			{
				if( m_midTexture.ReRegisterName )
				{
					m_midTexture.ReRegisterName = false;
					UIUtils.RegisterUniformName( UniqueId, m_midTexture.PropertyName );
				}

				m_midTexture.CheckDelayedDirtyProperty();
				m_midTexture.CheckPropertyFromInspector();
				m_midTexture.CheckDuplicateProperty();

				if( m_botTexture.ReRegisterName )
				{
					m_botTexture.ReRegisterName = false;
					UIUtils.RegisterUniformName( UniqueId, m_botTexture.PropertyName );
				}

				m_botTexture.CheckDelayedDirtyProperty();
				m_botTexture.CheckPropertyFromInspector();
				m_botTexture.CheckDuplicateProperty();
			}

			CheckCustomSamplerUsable();
		}

		private const string MessageCustomSamplerPartial = "Sampling Macros option is turned OFF, so the custom sampler state only reaches the inputs fed by a Texture Array";

		// @diogo: the wired sampler state only reaches codegen through the macro path, which
		// plain 2D textures skip entirely, so Cylindrical can honor it on some inputs and not others
		private void CheckCustomSamplerUsable()
		{
			string warning = GetCustomSamplerWarning();
			if ( warning != null && ContainerGraph.CurrentShaderFunction == null )
			{
				ShowTab( NodeMessageType.Warning, warning );
			}
			else
			{
				HideTab();
			}
		}

		// Null when the wired sampler state reaches every sampled input.
		private string GetCustomSamplerWarning()
		{
			bool macrosOn = UIUtils.CurrentWindow.OutsideGraph.SamplingMacros;
			bool isCylindrical = ( m_selectedTriplanarType == TriplanarType.Cylindrical );
			int texCount = isCylindrical ? 3 : 1;
			int macroCount = 0;

			if ( ( macrosOn || m_topTexPort.DataType == WirePortDataType.SAMPLER2DARRAY ) && !GeneratorUtils.IsLegacyTemplateSampler( m_topTexPort ) )
			{
				macroCount++;
			}
			if ( isCylindrical )
			{
				if ( ( macrosOn || m_midTexPort.DataType == WirePortDataType.SAMPLER2DARRAY ) && !GeneratorUtils.IsLegacyTemplateSampler( m_midTexPort ) )
				{
					macroCount++;
				}
				if ( ( macrosOn || m_botTexPort.DataType == WirePortDataType.SAMPLER2DARRAY ) && !GeneratorUtils.IsLegacyTemplateSampler( m_botTexPort ) )
				{
					macroCount++;
				}
			}

			string warning = null;
			if ( m_ssPort.IsConnected && macroCount != texCount )
			{
				warning = ( macroCount == 0 ) ? SamplerStateNode.MessageCustomSamplerIgnored : MessageCustomSamplerPartial;
			}
			return warning;
		}

		public override void OnNodeLayout( DrawInfo drawInfo, NodeUpdateCache cache )
		{
			base.OnNodeLayout( drawInfo, cache );

			m_allPicker = m_previewRect;
			m_allPicker.x -= 43 * drawInfo.InvertedZoom;
			m_allPicker.width = 43 * drawInfo.InvertedZoom;

			m_startPicker = m_previewRect;
			m_startPicker.x -= 43 * drawInfo.InvertedZoom;
			m_startPicker.width = 43 * drawInfo.InvertedZoom;
			m_startPicker.height = 43 * drawInfo.InvertedZoom;

			m_pickerButton = m_startPicker;
			m_pickerButton.width = 30 * drawInfo.InvertedZoom;
			m_pickerButton.x = m_startPicker.xMax - m_pickerButton.width - 2;
			m_pickerButton.height = 10 * drawInfo.InvertedZoom;
			m_pickerButton.y = m_startPicker.yMax - m_pickerButton.height - 2;
		}



		public override void DrawGUIControls( DrawInfo drawInfo )
		{
			base.DrawGUIControls( drawInfo );

			if( !( drawInfo.CurrentEventType == EventType.MouseDown || drawInfo.CurrentEventType == EventType.MouseUp || drawInfo.CurrentEventType == EventType.ExecuteCommand || drawInfo.CurrentEventType == EventType.DragPerform ) )
				return;

			bool insideBox = m_allPicker.Contains( drawInfo.MousePosition );

			if( insideBox )
			{
				m_editing = true;
			}
			else if( m_editing && !insideBox && drawInfo.CurrentEventType != EventType.ExecuteCommand )
			{
				GUI.FocusControl( null );
				m_editing = false;
			}
		}
		private int m_pickId = 0;
		private int m_pickerControlID = -1;
		public override void Draw( DrawInfo drawInfo )
		{
			base.Draw( drawInfo );

			Rect pickerButtonClone = m_pickerButton;
			Rect startPickerClone = m_startPicker;

			if( m_editing )
			{
				// @diogo: control ids must be allocated on every pass, not just on the click,
				// or layout and repaint disagree and the picker reports an id we never issued
				int topPickerControlID = EditorGUIUtility.GetControlID( FocusType.Passive );
				if( GUI.Button( pickerButtonClone, string.Empty, GUIStyle.none ) )
				{
					EditorGUIUtility.ShowObjectPicker<Texture2D>( m_topTexture.Value, false, "", topPickerControlID );
					m_pickId = 0;
					m_pickerControlID = topPickerControlID;
				}

				if( m_selectedTriplanarType == TriplanarType.Cylindrical )
				{
					pickerButtonClone.y += startPickerClone.height;
					int midPickerControlID = EditorGUIUtility.GetControlID( FocusType.Passive );
					if( GUI.Button( pickerButtonClone, string.Empty, GUIStyle.none ) )
					{
						EditorGUIUtility.ShowObjectPicker<Texture2D>( m_midTexture.Value, false, "", midPickerControlID );
						m_pickId = 1;
						m_pickerControlID = midPickerControlID;
					}

					pickerButtonClone.y += startPickerClone.height;
					int botPickerControlID = EditorGUIUtility.GetControlID( FocusType.Passive );
					if( GUI.Button( pickerButtonClone, string.Empty, GUIStyle.none ) )
					{
						EditorGUIUtility.ShowObjectPicker<Texture2D>( m_botTexture.Value, false, "", botPickerControlID );
						m_pickId = 2;
						m_pickerControlID = botPickerControlID;
					}
				}

				string commandName = Event.current.commandName;
				UnityEngine.Object newValue = null;

				// @diogo: without matching the id back, any object picker in the editor feeds this node
				bool ownPicker = m_pickerControlID > -1 && EditorGUIUtility.GetObjectPickerControlID() == m_pickerControlID;
				if( ownPicker && ( commandName.Equals( "ObjectSelectorUpdated" ) || commandName.Equals( "ObjectSelectorClosed" ) ) )
				{
					newValue = EditorGUIUtility.GetObjectPickerObject();
					if( m_pickId == 2 )
					{
						if( newValue != (UnityEngine.Object)m_botTexture.Value )
						{
							PreviewIsDirty = true;
							UndoRecordObject( "Changing value EditorGUIObjectField on node Triplanar Node" );
							m_botTexture.Value = newValue != null ? (Texture2D)newValue : null;

							if( m_materialMode )
								m_requireMaterialUpdate = true;
						}
					}
					else if( m_pickId == 1 )
					{
						if( newValue != (UnityEngine.Object)m_midTexture.Value )
						{
							PreviewIsDirty = true;
							UndoRecordObject( "Changing value EditorGUIObjectField on node Triplanar Node" );
							m_midTexture.Value = newValue != null ? (Texture2D)newValue : null;

							if( m_materialMode )
								m_requireMaterialUpdate = true;
						}
					}
					else
					{
						if( newValue != (UnityEngine.Object)m_topTexture.Value )
						{
							PreviewIsDirty = true;
							UndoRecordObject( "Changing value EditorGUIObjectField on node Triplanar Node" );
							m_topTexture.Value = newValue != null ? (Texture2D)newValue : null;

							if( m_materialMode )
								m_requireMaterialUpdate = true;
						}
					}

					if( commandName.Equals( "ObjectSelectorClosed" ) )
					{
						m_editing = false;
						m_pickerControlID = -1;
					}
				}

				if( GUI.Button( startPickerClone, string.Empty, GUIStyle.none ) )
				{
					if( m_topTexPort.IsConnected )
					{
						UIUtils.FocusOnNode( m_topTexPort.GetOutputNode( 0 ), 1, true );
					}
					else
					{
						if( m_topTexture.Value != null )
						{
							Selection.activeObject = m_topTexture.Value;
							EditorGUIUtility.PingObject( Selection.activeObject );
						}
					}
					m_editing = false;
				}

				if( m_selectedTriplanarType == TriplanarType.Cylindrical )
				{
					startPickerClone.y += startPickerClone.height;
					if( GUI.Button( startPickerClone, string.Empty, GUIStyle.none ) )
					{
						if( m_midTexPort.IsConnected )
						{
							UIUtils.FocusOnNode( m_midTexPort.GetOutputNode( 0 ), 1, true );
						}
						else
						{
							if( m_midTexture.Value != null )
							{
								Selection.activeObject = m_midTexture.Value;
								EditorGUIUtility.PingObject( Selection.activeObject );
							}
						}
						m_editing = false;
					}

					startPickerClone.y += startPickerClone.height;
					if( GUI.Button( startPickerClone, string.Empty, GUIStyle.none ) )
					{
						if( m_botTexPort.IsConnected )
						{
							UIUtils.FocusOnNode( m_botTexPort.GetOutputNode( 0 ), 1, true );
						}
						else
						{
							if( m_botTexture.Value != null )
							{
								Selection.activeObject = m_botTexture.Value;
								EditorGUIUtility.PingObject( Selection.activeObject );
							}
						}
						m_editing = false;
					}
				}
			}

			pickerButtonClone = m_pickerButton;
			startPickerClone = m_startPicker;

			if( drawInfo.CurrentEventType == EventType.Repaint )
			{
				// Top
				if( m_topTexPort.IsConnected )
				{
					EditorGUI.DrawPreviewTexture( startPickerClone, m_topTexPort.GetOutputConnection( 0 ).PreviewTexture2D( ASEPreviewSlices.DisplayScratchIndex ), null, ScaleMode.ScaleAndCrop );
				}
				else if( m_topTexture.Value != null )
				{
					EditorGUI.DrawPreviewTexture( startPickerClone, m_topTexture.Value, null, ScaleMode.ScaleAndCrop );
					if( ContainerGraph.LodLevel <= ParentGraph.NodeLOD.LOD2 )
						GUI.Label( pickerButtonClone, "Select", UIUtils.MiniSamplerButton );
				}
				else
				{
					GUI.Label( startPickerClone, string.Empty, UIUtils.ObjectFieldThumb );
					if( ContainerGraph.LodLevel <= ParentGraph.NodeLOD.LOD2 )
					{
						GUI.Label( startPickerClone, "None (Texture2D)", UIUtils.MiniObjectFieldThumbOverlay );
						GUI.Label( pickerButtonClone, "Select", UIUtils.MiniSamplerButton );
					}
				}
				GUI.Label( startPickerClone, string.Empty, UIUtils.GetCustomStyle( CustomStyle.SamplerFrame ) );

				if( m_selectedTriplanarType == TriplanarType.Cylindrical )
				{
					// Mid
					startPickerClone.y += startPickerClone.height;
					pickerButtonClone.y += startPickerClone.height;
					if( m_midTexPort.IsConnected )
					{
						EditorGUI.DrawPreviewTexture( startPickerClone, m_midTexPort.GetOutputConnection( 0 ).PreviewTexture2D( ASEPreviewSlices.DisplayScratchIndex + 1 ), null, ScaleMode.ScaleAndCrop );
					}
					else if( m_midTexture.Value != null )
					{
						EditorGUI.DrawPreviewTexture( startPickerClone, m_midTexture.Value, null, ScaleMode.ScaleAndCrop );
						if( ContainerGraph.LodLevel <= ParentGraph.NodeLOD.LOD2 )
							GUI.Label( pickerButtonClone, "Select", UIUtils.MiniSamplerButton );
					}
					else
					{
						GUI.Label( startPickerClone, string.Empty, UIUtils.ObjectFieldThumb );
						if( ContainerGraph.LodLevel <= ParentGraph.NodeLOD.LOD2 )
						{
							GUI.Label( startPickerClone, "None (Texture2D)", UIUtils.MiniObjectFieldThumbOverlay );
							GUI.Label( pickerButtonClone, "Select", UIUtils.MiniSamplerButton );
						}
					}
					GUI.Label( startPickerClone, string.Empty, UIUtils.GetCustomStyle( CustomStyle.SamplerFrame ) );

					// Bot
					startPickerClone.y += startPickerClone.height;
					startPickerClone.height = 42 * drawInfo.InvertedZoom;
					pickerButtonClone.y += startPickerClone.height;
					if( m_botTexPort.IsConnected )
					{
						EditorGUI.DrawPreviewTexture( startPickerClone, m_botTexPort.GetOutputConnection( 0 ).PreviewTexture2D( ASEPreviewSlices.DisplayScratchIndex + 2 ), null, ScaleMode.ScaleAndCrop );
					}
					else if( m_botTexture.Value != null )
					{
						EditorGUI.DrawPreviewTexture( startPickerClone, m_botTexture.Value, null, ScaleMode.ScaleAndCrop );
						if( ContainerGraph.LodLevel <= ParentGraph.NodeLOD.LOD2 )
							GUI.Label( pickerButtonClone, "Select", UIUtils.MiniSamplerButton );
					}
					else
					{
						GUI.Label( startPickerClone, string.Empty, UIUtils.ObjectFieldThumb );
						if( ContainerGraph.LodLevel <= ParentGraph.NodeLOD.LOD2 )
						{
							GUI.Label( startPickerClone, "None (Texture2D)", UIUtils.MiniObjectFieldThumbOverlay );
							GUI.Label( pickerButtonClone, "Select", UIUtils.MiniSamplerButton );
						}
					}
					GUI.Label( startPickerClone, string.Empty, UIUtils.GetCustomStyle( CustomStyle.SamplerFrame ) );
				}
			}
		}

		public override void OnNodeDoubleClicked( Vector2 currentMousePos2D )
		{
			if( currentMousePos2D.y - m_globalPosition.y > Constants.NODE_HEADER_HEIGHT + Constants.NODE_HEADER_EXTRA_HEIGHT )
			{
				ContainerGraph.ParentWindow.ParametersWindow.IsMaximized = !ContainerGraph.ParentWindow.ParametersWindow.IsMaximized;
			}
			else
			{
				m_editPropertyNameMode = true;
				GUI.FocusControl( m_uniqueName );
				TextEditor te = (TextEditor)GUIUtility.GetStateObject( typeof( TextEditor ), GUIUtility.keyboardControl );
				if( te != null )
				{
					te.SelectAll();
				}
			}
		}

		public override void OnNodeSelected( bool value )
		{
			base.OnNodeSelected( value );
			if( !value )
				m_editPropertyNameMode = false;
		}

		public override void DrawTitle( Rect titlePos )
		{
			if( m_editPropertyNameMode )
			{
				titlePos.height = Constants.NODE_HEADER_HEIGHT;
				EditorGUI.BeginChangeCheck();
				GUI.SetNextControlName( m_uniqueName );
				m_propertyInspectorName = GUITextField( titlePos, m_propertyInspectorName, UIUtils.GetCustomStyle( CustomStyle.NodeTitle ) );
				if( EditorGUI.EndChangeCheck() )
				{
					SetTitleText( m_propertyInspectorName );
				}

				if( Event.current.isKey && ( Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter ) )
				{
					m_editPropertyNameMode = false;
					GUIUtility.keyboardControl = 0;
				}
			}
			else
			{
				base.DrawTitle( titlePos );
			}
		}

		private string GetScaleOffsetForTexture( ref MasterNodeDataCollector dataCollector, InputPort texPort, TexturePropertyNode texProp, ref Vector4Node texSTHelper )
		{
			bool hasScaleOffset = true;
			if ( texPort.IsConnected )
			{
				var connectedTexProp = texPort.GetOutputNodeWhichIsNotRelay( 0 ) as TexturePropertyNode;
				if ( connectedTexProp != null )
				{
					hasScaleOffset = !connectedTexProp.GetPropertyValue().Contains( "[NoScaleOffset]" );
					texProp = connectedTexProp;
				}
			}

			string texCoordsST = string.Empty;
			if ( hasScaleOffset )
			{
				if ( texSTHelper == null )
				{
					texSTHelper = CreateInstance<Vector4Node>();
					texSTHelper.ContainerGraph = ContainerGraph;
					texSTHelper.SetBaseUniqueId( UniqueId, true );
					texSTHelper.RegisterPropertyOnInstancing = false;
				}

				texSTHelper.AddGlobalToSRPBatcher = ( texProp.CurrentParameterType != PropertyType.Global );
				texSTHelper.CurrentParameterType = PropertyType.Global;
				texSTHelper.SetRawVariableMode( texProp.CurrentVariableMode );

				texSTHelper.ResetOutputLocals();
				texSTHelper.SetRawPropertyName( texProp.PropertyName + "_ST" );
				texCoordsST = texSTHelper.GenerateShaderForOutput( 0, ref dataCollector, false );
			}
			return texCoordsST;
		}

		private string GetSamplerStateForTexture( ref MasterNodeDataCollector dataCollector, string texture, InputPort texPort )
		{
			string samplerState;
			if ( m_ssPort.IsConnected )
			{
				samplerState = m_ssPort.GeneratePortInstructions( ref dataCollector );
			}
			else
			{
				VariableMode varMode = ( texPort.GetOutputNodeWhichIsNotRelay( 0 ) is TexturePropertyNode connectedTexProp ) ? connectedTexProp.CurrentVariableMode : VariableMode.Create;
				samplerState = GeneratorUtils.GenerateSamplerState( ref dataCollector, UniqueId, texture, varMode );
			}
			return samplerState;
		}

		public override string GenerateShaderForOutput( int outputId, ref MasterNodeDataCollector dataCollector, bool ignoreLocalvar )
		{
			if( m_outputPorts[ 0 ].IsLocalValue( dataCollector.PortCategory ) )
				return GetOutputColorItem( 0, outputId, m_outputPorts[ 0 ].LocalValue( dataCollector.PortCategory ) );

			bool isCustom = ( m_projection == TriplanarProjection.Custom );
			StructDefinitionData mappingDefinition = isCustom ? MappingDefinition : null;
			if ( isCustom )
			{
				string mappingError = null;
				if ( mappingDefinition == null || mappingDefinition.Fields.Count < 8 )
				{
					mappingError = MissingMappingStructError;
				}
				else if ( mappingDefinition.DeclarationMode == VariableMode.Create && !dataCollector.AddStruct( UniqueId, mappingDefinition.CodeName, mappingDefinition.BuildDeclaration( CurrentPrecisionType ) ) )
				{
					mappingError = string.Format( MappingStructClashError, mappingDefinition.CodeName );
				}

				if ( mappingError != null )
				{
					UIUtils.ShowMessage( UniqueId, mappingError, MessageSeverity.Error );
					return GetOutputPortByUniqueId( outputId ).ErrorValue;
				}
			}

			ParentGraph outsideGraph = UIUtils.CurrentWindow.OutsideGraph;
			// @diogo: a template-declared legacy sampler can only be sampled through the texXD intrinsics (#241)
			bool legacyTop = GeneratorUtils.IsLegacyTemplateSampler( m_topTexPort );
			bool legacyMid = GeneratorUtils.IsLegacyTemplateSampler( m_midTexPort );
			bool legacyBot = GeneratorUtils.IsLegacyTemplateSampler( m_botTexPort );

			dataCollector.AddPropertyNode( m_topTexture );
			dataCollector.AddPropertyNode( m_midTexture );
			dataCollector.AddPropertyNode( m_botTexture );

			bool isVertex = ( dataCollector.PortCategory == MasterNodePortCategory.Tessellation || dataCollector.PortCategory == MasterNodePortCategory.Vertex );

			string texTop = string.Empty;
			string texMid = string.Empty;
			string texBot = string.Empty;
			string ssTop = string.Empty;
			string ssMid = string.Empty;
			string ssBot = string.Empty;
			string stTop = string.Empty;
			string stMid = string.Empty;
			string stBot = string.Empty;

			if ( m_topTexPort.IsConnected )
			{
				texTop = m_topTexPort.GeneratePortInstructions( ref dataCollector );
			}
			else
			{
				dataCollector.AddToUniforms( UniqueId, m_topTexture.GetTexture2DUniformValue() );
				dataCollector.AddToProperties( UniqueId, m_topTexture.GetTexture2DPropertyValue(), m_topTexture.OrderIndex );
				texTop = m_topTexture.PropertyName;
			}

			stTop = GetScaleOffsetForTexture( ref dataCollector, m_topTexPort, m_topTexture, ref m_topTexSTHelper );
			stTop = !string.IsNullOrEmpty( stTop ) ? stTop : "float4( 1, 1, 0, 0 )";

			if ( m_selectedTriplanarType == TriplanarType.Spherical )
			{
				texMid = texTop;
				texBot = texTop;

				stMid = stTop;
				stBot = stTop;

				if ( !legacyTop && ( outsideGraph.SamplingMacros || m_topTexPort.DataType == WirePortDataType.SAMPLER2DARRAY ) )
					ssTop = GetSamplerStateForTexture( ref dataCollector, texTop, m_topTexPort );
			}
			else
			{
				if( m_midTexPort.IsConnected )
				{
					texMid = m_midTexPort.GeneratePortInstructions( ref dataCollector );
				}
				else
				{
					dataCollector.AddToUniforms( UniqueId, m_midTexture.GetTexture2DUniformValue() );
					dataCollector.AddToProperties( UniqueId, m_midTexture.GetTexture2DPropertyValue(), m_midTexture.OrderIndex );
					texMid = m_midTexture.PropertyName;
				}

				if( m_botTexPort.IsConnected )
				{
					texBot = m_botTexPort.GeneratePortInstructions( ref dataCollector );
				}
				else
				{
					dataCollector.AddToUniforms( UniqueId, m_botTexture.GetTexture2DUniformValue() );
					dataCollector.AddToProperties( UniqueId, m_botTexture.GetTexture2DPropertyValue(), m_botTexture.OrderIndex );
					texBot = m_botTexture.PropertyName;
				}

				stMid = GetScaleOffsetForTexture( ref dataCollector, m_midTexPort, m_midTexture, ref m_midTexSTHelper );
				stBot = GetScaleOffsetForTexture( ref dataCollector, m_botTexPort, m_botTexture, ref m_botTexSTHelper );
				stMid = !string.IsNullOrEmpty( stMid ) ? stMid : "float4( 1, 1, 0, 0 )";
				stBot = !string.IsNullOrEmpty( stBot ) ? stBot : "float4( 1, 1, 0, 0 )";

				if ( !legacyTop && ( outsideGraph.SamplingMacros || m_topTexPort.DataType == WirePortDataType.SAMPLER2DARRAY ) )
					ssTop = GetSamplerStateForTexture( ref dataCollector, texTop, m_topTexPort );
				if( !legacyMid && ( outsideGraph.SamplingMacros || m_midTexPort.DataType == WirePortDataType.SAMPLER2DARRAY ) )
					ssMid = GetSamplerStateForTexture( ref dataCollector, texMid, m_midTexPort );
				if( !legacyBot && ( outsideGraph.SamplingMacros || m_botTexPort.DataType == WirePortDataType.SAMPLER2DARRAY ) )
					ssBot = GetSamplerStateForTexture( ref dataCollector, texBot, m_botTexPort );
			}

			string ssWarning = GetCustomSamplerWarning();
			if ( ssWarning != null )
			{
				dataCollector.ShowPassWarning( UniqueId, ssWarning );
			}

			if ( !isVertex )
			{
				if ( !isCustom )
				{
					dataCollector.AddToInput( UniqueId, SurfaceInputs.WORLD_POS );
				}
				dataCollector.AddToInput( UniqueId, SurfaceInputs.WORLD_NORMAL, UIUtils.CurrentWindow.CurrentGraph.CurrentPrecision );
				dataCollector.AddToInput( UniqueId, SurfaceInputs.INTERNALDATA, addSemiColon: false );
				dataCollector.ForceNormal = true;
			}

			string topIndex = "0";
			string midIndex = "0";
			string botIndex = "0";
			if( m_topIndexPort.Visible )
				topIndex = m_topIndexPort.GeneratePortInstructions( ref dataCollector );
			if( m_midIndexPort.Visible )
				midIndex = m_midIndexPort.GeneratePortInstructions( ref dataCollector );
			if( m_botIndexPort.Visible )
				botIndex = m_botIndexPort.GeneratePortInstructions( ref dataCollector );

			string tiling = m_tilingPort.GeneratePortInstructions( ref dataCollector );
			string falloff = m_falloffPort.GeneratePortInstructions( ref dataCollector );

			bool scaleNormals = false;
			if( m_scalePort.IsConnected || ( m_scalePort.IsConnected && ( m_scalePort.Vector3InternalData == Vector3.one || m_scalePort.FloatInternalData == 1 ) ) )
				scaleNormals = true;

			MipType mip = isVertex ? MipType.MipLevel : MipType.Auto;
			string samplingTriplanar = string.Empty;
			string headerID = string.Empty;
			string header = string.Empty;
			string callHeader = string.Empty;
			string samplers = string.Empty;
			string extraArguments = string.Empty;
			List<string> triplanarBody = new List<string>();

			if ( m_projection == TriplanarProjection.Biplanar )
			{
				GenerateBiplanarBody( ref dataCollector, outsideGraph, isVertex, legacyTop, legacyMid, legacyBot, scaleNormals, triplanarBody, ref headerID, ref samplers, ref extraArguments );
			}
			else if ( isCustom )
			{
				GenerateMappedBody( ref dataCollector, outsideGraph, isVertex, legacyTop, legacyMid, legacyBot, scaleNormals, mappingDefinition, triplanarBody, ref headerID, ref samplers, ref extraArguments );
			}
			else
			{
				GenerateTriplanarBody( ref dataCollector, outsideGraph, isVertex, mip, legacyTop, legacyMid, legacyBot, scaleNormals, triplanarBody, ref headerID, ref samplers, ref extraArguments );
			}

			string samplingName = ( m_projection == TriplanarProjection.Biplanar ) ? "Biplanar" : ( isCustom ? "TriplanarMapped" : "Triplanar" );
			string type = UIUtils.WirePortToCgType( m_outputPorts[ 0 ].DataType );
			header = string.Format( m_functionHeader, type, samplingName + "Sampling", headerID, samplers );
			callHeader = string.Format( m_functionCall, samplingName + "Sampling", headerID, "{0}, {1}, {2}, {3}, {4}, {5}, {6}" + extraArguments );

			IOUtils.AddFunctionHeader( ref samplingTriplanar, header );
			foreach( string line in triplanarBody )
				IOUtils.AddFunctionLine( ref samplingTriplanar, line );
			IOUtils.CloseFunctionBody( ref samplingTriplanar );

			// @diogo: the Coords struct already carries the projection and its normal, so Custom leaves both unused
			string pos = isCustom ? "float3( 0, 0, 0 )" : GeneratorUtils.GenerateWorldPosition( ref dataCollector, UniqueId );
			string norm = isCustom ? "float3( 0, 0, 0 )" : GeneratorUtils.GenerateWorldNormal( ref dataCollector, UniqueId );
			string worldToTangent = string.Empty;
			if( m_normalCorrection && m_normalSpace == ViewSpace.Tangent )
				worldToTangent = GeneratorUtils.GenerateWorldToTangentMatrix( ref dataCollector, UniqueId, CurrentPrecisionType );

			if( !isCustom && m_selectedTriplanarSpace == TriplanarSpace.Object )
			{
				if( m_normalCorrection && m_normalSpace == ViewSpace.Tangent )
				{
					string vt = GeneratorUtils.GenerateVertexTangent( ref dataCollector, UniqueId, CurrentPrecisionType, WirePortDataType.FLOAT3 );
					string vbt = GeneratorUtils.GenerateVertexBitangent( ref dataCollector, UniqueId, CurrentPrecisionType );
					norm = GeneratorUtils.GenerateVertexNormal( ref dataCollector, UniqueId, CurrentPrecisionType );
					dataCollector.AddLocalVariable( UniqueId, "float3x3 objectToTangent = float3x3("+ vt + ", "+ vbt + ", "+ norm + ");" );
					pos = GeneratorUtils.GenerateVertexPosition( ref dataCollector, UniqueId, WirePortDataType.FLOAT3 );
					worldToTangent = "objectToTangent";
				}
				else
				{
					pos = GeneratorUtils.GenerateVertexPosition( ref dataCollector, UniqueId, WirePortDataType.FLOAT3 );
					norm = GeneratorUtils.GenerateVertexNormal( ref dataCollector, UniqueId, CurrentPrecisionType );
				}
			}

			if( m_posPort.IsConnected )
			{
				pos = m_posPort.GeneratePortInstructions( ref dataCollector );
			}

			string call = string.Empty;
			string normalScale = m_scalePort.GeneratePortInstructions( ref dataCollector );

			// @diogo: the struct parameter follows the last texture's, so it rides that argument
			string mapping = string.Empty;
			string mappingVarName = string.Empty;
			if ( isCustom )
			{
				// @diogo: a local keeps the struct's Space readable after the call, even for the zeroed fallback
				mappingVarName = "triplanarCoords" + OutputId;
				dataCollector.AddToLocalVariables( dataCollector.PortCategory, UniqueId, mappingDefinition.CodeName + " " + mappingVarName + " = " + GenerateMappingValue( ref dataCollector, mappingDefinition.CodeName ) + ";" );
				mapping = ", " + mappingVarName;
			}

			stTop = ", " + stTop;
			stMid = ", " + stMid;
			stBot = ", " + stBot;

			ssTop = !string.IsNullOrEmpty( ssTop ) ? ", " + ssTop : ssTop;
			ssMid = !string.IsNullOrEmpty( ssMid ) ? ", " + ssMid : ssMid;
			ssBot = !string.IsNullOrEmpty( ssBot ) ? ", " + ssBot : ssBot;


			if ( m_selectedTriplanarType == TriplanarType.Spherical )
				call = dataCollector.AddFunctions( callHeader, samplingTriplanar, texTop + stTop + ssTop + mapping, pos, norm, falloff, tiling, normalScale, topIndex );
			else
				call = dataCollector.AddFunctions( callHeader, samplingTriplanar, texTop + stTop + ssTop, texMid + stMid + ssMid, texBot + stBot + ssBot + mapping, pos, norm, falloff, tiling, normalScale, "float3(" + topIndex + "," + midIndex + "," + botIndex + ")" );
			string triplanarVarName = samplingName.ToLowerInvariant() + OutputId;

			dataCollector.AddToLocalVariables( dataCollector.PortCategory, UniqueId, type + " "+ triplanarVarName + " = " + call + ";" );
			if ( isCustom && m_normalCorrection )
			{
				// @diogo: Custom's normal comes back in the struct's space, so an Object one is brought to World first
				string worldMappedVarName = "world" + samplingName + "Normal" + OutputId;
				string objectToWorld = GeneratorUtils.GenerateWorldNormal( ref dataCollector, UniqueId, CurrentPrecisionType, triplanarVarName, OutputId, ViewSpace.Object );
				dataCollector.AddToLocalVariables( dataCollector.PortCategory, UniqueId, "float3 " + worldMappedVarName + " = ( " + mappingVarName + "." + mappingDefinition.Fields[ 7 ].Name + " == 1 ) ? " + objectToWorld + " : " + triplanarVarName + ";" );
				triplanarVarName = worldMappedVarName;
			}
			if( m_normalCorrection && m_normalSpace == ViewSpace.Tangent )
			{
				string tanTriplanarVarName = "tan" + samplingName + "Normal" + OutputId;

				dataCollector.AddToLocalVariables( dataCollector.PortCategory, UniqueId, "float3 " + tanTriplanarVarName + " = mul( " + worldToTangent + ", "+ triplanarVarName + " );" );

				m_outputPorts[ 0 ].SetLocalValue( tanTriplanarVarName, dataCollector.PortCategory );

				return GetOutputVectorItem( 0, outputId, tanTriplanarVarName );
			}
			else
			{
				m_outputPorts[ 0 ].SetLocalValue( triplanarVarName , dataCollector.PortCategory );
				return GetOutputVectorItem( 0, outputId, triplanarVarName );
			}
		}

		private void GenerateTriplanarBody( ref MasterNodeDataCollector dataCollector, ParentGraph outsideGraph, bool isVertex, MipType mip, bool legacyTop, bool legacyMid, bool legacyBot, bool scaleNormals, List<string> body, ref string headerID, ref string samplers, ref string extraArguments )
		{
			body.AddRange( m_functionSamplingBodyProj );
			if ( m_skipLowWeights )
			{
				// @diogo: only the fragment body takes derivatives, so the vertex body needs its own name
				headerID += OutputId + ( isVertex ? "Vert" : string.Empty );
			}
			else
			{
				headerID += OutputId;
			}
			if( m_selectedTriplanarType == TriplanarType.Spherical )
			{
				samplers = GeneratorUtils.GetPropertyDeclaraction( "topTexMap", m_topTexPort.DataType, ", ", legacyTop ) + "float4 topST, " + GeneratorUtils.GetSamplerDeclaraction( "samplertopTexMap", m_topTexPort.DataType, ", ", legacyTop );

				string xUV = "tiling * worldPos.zy * float2(  nsign.x, 1.0 )";
				string yUV = "tiling * worldPos.xz * float2(  nsign.y, 1.0 )";
				string zUV = "tiling * worldPos.xy * float2( -nsign.z, 1.0 )";


				xUV = string.Format( "{0} * topST.xy + topST.zw", xUV );
				yUV = string.Format( "{0} * topST.xy + topST.zw", yUV );
				zUV = string.Format( "{0} * topST.xy + topST.zw", zUV );

				if( m_topTexPort.DataType == WirePortDataType.SAMPLER2DARRAY )
				{
					xUV = outsideGraph.IsSRP ? xUV + ", index.x" : "float3( " + xUV + ", index.x )";
					yUV = outsideGraph.IsSRP ? yUV + ", index.x" : "float3( " + yUV + ", index.x )";
					zUV = outsideGraph.IsSRP ? zUV + ", index.x" : "float3( " + zUV + ", index.x )";
				}

				if ( m_skipLowWeights )
				{
					List<string> signs = new List<string>();
					List<string> returnLines = m_functionSamplingBodyReturnSphere;
					if ( m_normalCorrection )
					{
						ConvertListTo( dataCollector, scaleNormals, scaleNormals ? m_functionSamplingBodySignsSphereScale : m_functionSamplingBodySignsSphere, signs );
						returnLines = m_functionSamplingBodyReturnSphereSkipNormalize;
					}

					AddSkipSetup( ref dataCollector, isVertex, m_functionSamplingBodySkipSphere, body );
					body.Add( "half4 xNorm = 0; half4 yNorm = 0; half4 zNorm = 0;" );
					AddSkipPlane( ref dataCollector, isVertex, body, "projNormal.x", "xNorm", m_topTexPort, "topTexMap", "topST", xUV, legacyTop, ".zy * float2(  nsign.x, 1.0 )", m_normalCorrection ? signs[ 0 ] : null );
					AddSkipPlane( ref dataCollector, isVertex, body, "projNormal.y", "yNorm", m_topTexPort, "topTexMap", "topST", yUV, legacyTop, ".xz * float2(  nsign.y, 1.0 )", m_normalCorrection ? signs[ 1 ] : null );
					AddSkipPlane( ref dataCollector, isVertex, body, "projNormal.z", "zNorm", m_topTexPort, "topTexMap", "topST", zUV, legacyTop, ".xy * float2( -nsign.z, 1.0 )", m_normalCorrection ? signs[ 2 ] : null );
					body.AddRange( returnLines );
				}
				else
				{
					body.Add( "half4 xNorm; half4 yNorm; half4 zNorm;" );
					body.Add( "xNorm = " + GeneratorUtils.GenerateSamplingCall( ref dataCollector, m_topTexPort.DataType, "topTexMap", "samplertopTexMap", xUV, legacyTop, mip, "0" ) + ";" );
					body.Add( "yNorm = " + GeneratorUtils.GenerateSamplingCall( ref dataCollector, m_topTexPort.DataType, "topTexMap", "samplertopTexMap", yUV, legacyTop, mip, "0" ) + ";" );
					body.Add( "zNorm = " + GeneratorUtils.GenerateSamplingCall( ref dataCollector, m_topTexPort.DataType, "topTexMap", "samplertopTexMap", zUV, legacyTop, mip, "0" ) + ";" );

					if( m_normalCorrection )
					{
						if( scaleNormals )
						{
							ConvertListTo( dataCollector, true, m_functionSamplingBodySignsSphereScale, body );
						}
						else
						{
							ConvertListTo( dataCollector, false, m_functionSamplingBodySignsSphere, body );
						}
						body.AddRange( m_functionSamplingBodyReturnSphereNormalize );
					}
					else
					{
						body.AddRange( m_functionSamplingBodyReturnSphere );
					}
				}
			}
			else
			{
				string topArgs = GeneratorUtils.GetPropertyDeclaraction( "topTexMap", m_topTexPort.DataType, ", ", legacyTop ) + "float4 topST, " + GeneratorUtils.GetSamplerDeclaraction( "samplertopTexMap", m_topTexPort.DataType, ", ", legacyTop );
				string midArgs = GeneratorUtils.GetPropertyDeclaraction( "midTexMap", m_midTexPort.DataType, ", ", legacyMid ) + "float4 midST, " + GeneratorUtils.GetSamplerDeclaraction( "samplermidTexMap", m_midTexPort.DataType, ", ", legacyMid );
				string botArgs = GeneratorUtils.GetPropertyDeclaraction( "botTexMap", m_botTexPort.DataType, ", ", legacyBot ) + "float4 botST, " + GeneratorUtils.GetSamplerDeclaraction( "samplerbotTexMap", m_botTexPort.DataType, ", ", legacyBot );

				samplers = topArgs + midArgs + botArgs;

				string uvTop    = "tiling * worldPos.xz * float2(  nsign.y, 1.0 )";
				string uvMid    = "tiling * worldPos.zy * float2(  nsign.x, 1.0 )";
				string uvMidNeg = "tiling * worldPos.xy * float2( -nsign.z, 1.0 )";
				string uvBot    = "tiling * worldPos.xz * float2(  nsign.y, 1.0 )";

				uvTop = string.Format( "{0} * topST.xy + topST.zw", uvTop );
				uvMid = string.Format( "{0} * midST.xy + midST.zw", uvMid );
				uvMidNeg = string.Format( "{0} * midST.xy + midST.zw", uvMidNeg );
				uvBot = string.Format( "{0} * botST.xy + botST.zw", uvBot );

				if( m_topTexPort.DataType == WirePortDataType.SAMPLER2DARRAY )
				{
					uvTop = outsideGraph.IsSRP ? uvTop + ", index.x" : "float3( " + uvTop + ", index.x )";
				}
				if ( m_midTexPort.DataType == WirePortDataType.SAMPLER2DARRAY )
				{
					uvMid = outsideGraph.IsSRP ? uvMid + ", index.y" : "float3( " + uvMid + ", index.y )";
					uvMidNeg = outsideGraph.IsSRP ? uvMidNeg + ", index.y" : "float3( " + uvMidNeg + ", index.y )";
				}
				if ( m_botTexPort.DataType == WirePortDataType.SAMPLER2DARRAY )
				{
					uvBot = outsideGraph.IsSRP ? uvBot + ", index.z" : "float3( " + uvBot + ", index.z )";
				}

				extraArguments = ", {7}, {8}";
				body.AddRange( m_functionSamplingBodyNegProj );

				if ( m_skipLowWeights )
				{
					List<string> signs = new List<string>();
					List<string> returnLines = m_functionSamplingBodyReturnCylinder;
					if ( m_normalCorrection )
					{
						if ( scaleNormals && !( dataCollector.IsTemplate && dataCollector.IsSRP ) )
						{
							dataCollector.AddToIncludes( UniqueId, Constants.UnityStandardUtilsLibFuncs );
						}

						ConvertListTo( dataCollector, scaleNormals, scaleNormals ? m_functionSamplingBodySignsSphereScale : m_functionSamplingBodySignsSphere, signs );
						ConvertListTo( dataCollector, scaleNormals, scaleNormals ? m_functionSamplingBodySignsCylinderScale : m_functionSamplingBodySignsCylinder, signs );
						returnLines = m_functionSamplingBodyReturnCylinderSkipNormalize;
					}

					AddSkipSetup( ref dataCollector, isVertex, m_functionSamplingBodySkipCylinder, body );
					body.Add( "half4 xNorm = 0; half4 yNorm = 0; half4 yNormN = 0; half4 zNorm = 0;" );
					AddSkipPlane( ref dataCollector, isVertex, body, "projNormal.x", "xNorm", m_midTexPort, "midTexMap", "midST", uvMid, legacyMid, ".zy * float2(  nsign.x, 1.0 )", m_normalCorrection ? signs[ 0 ] : null );
					AddSkipPlane( ref dataCollector, isVertex, body, "projNormal.y", "yNorm", m_topTexPort, "topTexMap", "topST", uvTop, legacyTop, ".xz * float2(  nsign.y, 1.0 )", m_normalCorrection ? signs[ 1 ] : null );
					AddSkipPlane( ref dataCollector, isVertex, body, "negProjNormalY", "yNormN", m_botTexPort, "botTexMap", "botST", uvBot, legacyBot, ".xz * float2(  nsign.y, 1.0 )", m_normalCorrection ? signs[ 3 ] : null );
					AddSkipPlane( ref dataCollector, isVertex, body, "projNormal.z", "zNorm", m_midTexPort, "midTexMap", "midST", uvMidNeg, legacyMid, ".xy * float2( -nsign.z, 1.0 )", m_normalCorrection ? signs[ 2 ] : null );
					body.AddRange( returnLines );
				}
				else
				{
					body.Add( "half4 xNorm; half4 yNorm; half4 yNormN; half4 zNorm;" );
					body.Add( "xNorm  = " + GeneratorUtils.GenerateSamplingCall( ref dataCollector, m_midTexPort.DataType, "midTexMap", "samplermidTexMap", uvMid, legacyMid, mip, "0" ) + ";" );
					body.Add( "yNorm  = " + GeneratorUtils.GenerateSamplingCall( ref dataCollector, m_topTexPort.DataType, "topTexMap", "samplertopTexMap", uvTop, legacyTop, mip, "0" ) + ";" );
					body.Add( "yNormN = " + GeneratorUtils.GenerateSamplingCall( ref dataCollector, m_botTexPort.DataType, "botTexMap", "samplerbotTexMap", uvBot, legacyBot, mip, "0" ) + ";" );
					body.Add( "zNorm  = " + GeneratorUtils.GenerateSamplingCall( ref dataCollector, m_midTexPort.DataType, "midTexMap", "samplermidTexMap", uvMidNeg, legacyMid, mip, "0" ) + ";" );

					if( m_normalCorrection )
					{
						if( scaleNormals )
						{
							if( !( dataCollector.IsTemplate && dataCollector.IsSRP ) )
							{
								dataCollector.AddToIncludes( UniqueId, Constants.UnityStandardUtilsLibFuncs );
							}

							ConvertListTo( dataCollector, true, m_functionSamplingBodySignsSphereScale, body );
							ConvertListTo( dataCollector, true, m_functionSamplingBodySignsCylinderScale, body );
						}
						else
						{
							ConvertListTo( dataCollector, false, m_functionSamplingBodySignsSphere, body );
							ConvertListTo( dataCollector, false, m_functionSamplingBodySignsCylinder, body );
						}
						body.AddRange( m_functionSamplingBodyReturnCylinderNormalize );
					}
					else
					{
						body.AddRange( m_functionSamplingBodyReturnCylinder );
					}
				}
			}
		}

		private void AddSkipSetup( ref MasterNodeDataCollector dataCollector, bool isVertex, List<string> cut, List<string> body )
		{
			body.AddRange( cut );
			if ( !isVertex )
			{
				body.Add( "float3 dpdx = ddx( worldPos );" );
				body.Add( "float3 dpdy = ddy( worldPos );" );
				dataCollector.NotifyDivergenceHazard( UniqueId );
			}
		}

		// Emits one Triplanar projection's fetch, and its reorientation when given, inside a branch on its weight.
		private void AddSkipPlane( ref MasterNodeDataCollector dataCollector, bool isVertex, List<string> body, string weight, string dest, InputPort texPort, string texName, string stName, string uv, bool legacy, string plane, string reorient )
		{
			string sample = string.Empty;
			if ( isVertex )
			{
				sample = GeneratorUtils.GenerateSamplingCall( ref dataCollector, texPort.DataType, texName, "sampler" + texName, uv, legacy, MipType.MipLevel, "0" );
			}
			else
			{
				sample = GeneratorUtils.GenerateSamplingCall( ref dataCollector, texPort.DataType, texName, "sampler" + texName, uv, legacy, MipType.Derivative, "tiling * dpdx" + plane + " * " + stName + ".xy", "tiling * dpdy" + plane + " * " + stName + ".xy" );
			}

			List<string> lines = new List<string>() { dest + " = " + sample + ";" };
			if ( reorient != null )
			{
				lines.Add( reorient );
			}
			AddWeightBranch( body, weight, lines );
		}

		private static void AddWeightBranch( List<string> body, string weight, List<string> lines )
		{
			AddBlock( body, "UNITY_BRANCH if ( " + weight + " > 0 )", lines );
		}

		// Emits head, then lines inside a braced block, one indent deeper.
		private static void AddBlock( List<string> body, string head, List<string> lines )
		{
			body.Add( head );
			body.Add( "{" );
			for ( int i = 0; i < lines.Count; i++ )
			{
				body.Add( "\t" + lines[ i ] );
			}
			body.Add( "}" );
		}

		private void GenerateBiplanarBody( ref MasterNodeDataCollector dataCollector, ParentGraph outsideGraph, bool isVertex, bool legacyTop, bool legacyMid, bool legacyBot, bool scaleNormals, List<string> body, ref string headerID, ref string samplers, ref string extraArguments )
		{
			// @diogo: the vertex body has no derivatives, so it needs its own function name
			headerID += OutputId + ( isVertex ? "Vert" : string.Empty );

			bool isCylindrical = m_selectedTriplanarType == TriplanarType.Cylindrical;

			if ( !isCylindrical )
			{
				samplers = GeneratorUtils.GetPropertyDeclaraction( "topTexMap", m_topTexPort.DataType, ", ", legacyTop ) + "float4 topST, " + GeneratorUtils.GetSamplerDeclaraction( "samplertopTexMap", m_topTexPort.DataType, ", ", legacyTop );
			}
			else
			{
				string topArgs = GeneratorUtils.GetPropertyDeclaraction( "topTexMap", m_topTexPort.DataType, ", ", legacyTop ) + "float4 topST, " + GeneratorUtils.GetSamplerDeclaraction( "samplertopTexMap", m_topTexPort.DataType, ", ", legacyTop );
				string midArgs = GeneratorUtils.GetPropertyDeclaraction( "midTexMap", m_midTexPort.DataType, ", ", legacyMid ) + "float4 midST, " + GeneratorUtils.GetSamplerDeclaraction( "samplermidTexMap", m_midTexPort.DataType, ", ", legacyMid );
				string botArgs = GeneratorUtils.GetPropertyDeclaraction( "botTexMap", m_botTexPort.DataType, ", ", legacyBot ) + "float4 botST, " + GeneratorUtils.GetSamplerDeclaraction( "samplerbotTexMap", m_botTexPort.DataType, ", ", legacyBot );

				samplers = topArgs + midArgs + botArgs;
				extraArguments = ", {7}, {8}";
			}

			if ( !isVertex )
			{
				body.Add( "float3 dpdx = ddx( worldPos );" );
				body.Add( "float3 dpdy = ddy( worldPos );" );
				dataCollector.NotifyDivergenceHazard( UniqueId );
			}

			body.Add( "float3 nsign = sign( worldNormal );" );
			// @diogo: the remap threshold assumes a unit normal; rsqrt of a clamped length avoids the 0/0 that
			// normalize folds into a warning where the normal is constant zero (Surface Meta pass)
			body.Add( "float3 absNormal = abs( worldNormal * rsqrt( max( dot( worldNormal, worldNormal ), 1e-12 ) ) );" );
			body.Add( "int ma = ( absNormal.x > absNormal.y && absNormal.x > absNormal.z ) ? 0 : ( ( absNormal.y > absNormal.z ) ? 1 : 2 );" );
			body.Add( "int mi = ( absNormal.x <= absNormal.y && absNormal.x <= absNormal.z ) ? 0 : ( ( absNormal.y <= absNormal.z ) ? 1 : 2 );" );
			body.Add( "int me = 3 - ma - mi;" );

			string[] slots = { "Ma", "Me" };
			string[] axes = { "ma", "me" };

			for ( int i = 0; i < 2; i++ )
			{
				string slot = slots[ i ];
				string axis = axes[ i ];
				body.Add( "float2 sign" + slot + " = ( " + axis + " == 0 ) ? float2( nsign.x, 1.0 ) : ( ( " + axis + " == 1 ) ? float2( nsign.y, 1.0 ) : float2( -nsign.z, 1.0 ) );" );
				body.Add( "float2 uv" + slot + " = " + Pick2( axis, "worldPos" ) + " * sign" + slot + ";" );
				if ( !isVertex )
				{
					body.Add( "float2 dx" + slot + " = " + Pick2( axis, "dpdx" ) + " * sign" + slot + ";" );
					body.Add( "float2 dy" + slot + " = " + Pick2( axis, "dpdy" ) + " * sign" + slot + ";" );
				}
			}

			body.Add( "float wMa = " + Pick1( "ma", "absNormal" ) + ";" );
			body.Add( "float wMe = " + Pick1( "me", "absNormal" ) + ";" );
			body.Add( "float2 projWeight = saturate( ( float2( wMa, wMe ) - 0.5773 ) / ( 1.0 - 0.5773 ) );" );
			// @diogo: weighing the median against the major keeps the diagonals symmetric without an underflow floor
			body.Add( "float weightMe = pow( projWeight.y / max( projWeight.x, 1e-5 ), max( falloff, 1e-3 ) );" );
			body.Add( "projWeight = float2( 1.0, weightMe ) / ( 1.0 + weightMe );" );

			AddBiplanarSlots( ref dataCollector, outsideGraph, isVertex, legacyTop, legacyMid, legacyBot, scaleNormals, body, "tiling * ", "projWeight.y" );
			if ( !m_normalCorrection )
			{
				body.Add( "return sampleMa * projWeight.x + sampleMe * projWeight.y;" );
			}
			else
			{
				body.Add( "return normalize( nMa * projWeight.x + nMe * projWeight.y );" );
			}
		}

		// Emits both Biplanar slots' fetches, and in Normal Map mode their unpack and reorientation, from each
		// slot's uv, dx, dy and sign locals. tilingPrefix scales the uv and gradients, weightMe is the median's weight.
		private void AddBiplanarSlots( ref MasterNodeDataCollector dataCollector, ParentGraph outsideGraph, bool isVertex, bool legacyTop, bool legacyMid, bool legacyBot, bool scaleNormals, List<string> body, string tilingPrefix, string weightMe )
		{
			bool isCylindrical = m_selectedTriplanarType == TriplanarType.Cylindrical;
			MipType biplanarMip = isVertex ? MipType.MipLevel : MipType.Derivative;
			string[] slots = { "Ma", "Me" };
			string[] axes = { "ma", "me" };

			// @diogo: Skip Low Weights moves the median's lines into a branch on its weight; Color mode declares
			// its sample zero outside the branch, Normal Map mode declares its reoriented normal there instead
			List<string> meBranch = new List<string>();
			for ( int i = 0; i < 2; i++ )
			{
				string slot = slots[ i ];
				string axis = axes[ i ];
				bool skipSlot = m_skipLowWeights && i == 1;
				List<string> target = skipSlot ? meBranch : body;
				bool declare = !( skipSlot && !m_normalCorrection );
				string top = SampleCall( ref dataCollector, outsideGraph, isVertex, biplanarMip, m_topTexPort, "topTexMap", "topST", "x", legacyTop, slot, tilingPrefix );
				if ( !isCylindrical )
				{
					target.Add( ( declare ? "half4 " : string.Empty ) + "sample" + slot + " = " + top + ";" );
				}
				else
				{
					string mid = SampleCall( ref dataCollector, outsideGraph, isVertex, biplanarMip, m_midTexPort, "midTexMap", "midST", "y", legacyMid, slot, tilingPrefix );
					string bot = SampleCall( ref dataCollector, outsideGraph, isVertex, biplanarMip, m_botTexPort, "botTexMap", "botST", "z", legacyBot, slot, tilingPrefix );
					if ( declare )
					{
						target.Add( "half4 sample" + slot + ";" );
					}
					target.Add( "UNITY_BRANCH if ( " + axis + " != 1 ) { sample" + slot + " = " + mid + "; }" );
					target.Add( "else { UNITY_BRANCH if ( nsign.y >= 0 ) { sample" + slot + " = " + top + "; } else { sample" + slot + " = " + bot + "; } }" );
				}
			}

			if ( !m_normalCorrection )
			{
				if ( m_skipLowWeights )
				{
					body.Add( "half4 sampleMe = 0;" );
					AddWeightBranch( body, weightMe, meBranch );
				}
			}
			else
			{
				if ( scaleNormals && !( dataCollector.IsTemplate && dataCollector.IsSRP ) )
				{
					dataCollector.AddToIncludes( UniqueId, Constants.UnityStandardUtilsLibFuncs );
				}

				List<string> unpackFormats = new List<string>();
				List<string> unpackFormatsMe = new List<string>();
				for ( int i = 0; i < 2; i++ )
				{
					string slot = slots[ i ];
					string axis = axes[ i ];
					bool skipSlot = m_skipLowWeights && i == 1;
					List<string> target = skipSlot ? meBranch : body;
					List<string> formats = skipSlot ? unpackFormatsMe : unpackFormats;
					if ( scaleNormals && isCylindrical )
					{
						target.Add( "float scale" + slot + " = ( " + axis + " != 1 ) ? normalScale.y : ( ( nsign.y >= 0 ) ? normalScale.x : normalScale.z );" );
						formats.Add( "half3 unpack" + slot + " = {0}( sample" + slot + ", scale" + slot + " );" );
					}
					else if ( scaleNormals )
					{
						formats.Add( "half3 unpack" + slot + " = {0}( sample" + slot + ", normalScale.x );" );
					}
					else
					{
						formats.Add( "half3 unpack" + slot + " = {0}( sample" + slot + "{1} );" );
					}
				}
				ConvertListTo( dataCollector, scaleNormals, unpackFormats, body );
				if ( m_skipLowWeights )
				{
					ConvertListTo( dataCollector, scaleNormals, unpackFormatsMe, meBranch );
				}

				for ( int i = 0; i < 2; i++ )
				{
					string slot = slots[ i ];
					string axis = axes[ i ];
					bool skipSlot = m_skipLowWeights && i == 1;
					List<string> target = skipSlot ? meBranch : body;
					target.Add( "float3 tn" + slot + " = float3( unpack" + slot + ".xy * sign" + slot + " + " + Pick2( axis, "worldNormal" ) + ", " + Pick1( axis, "worldNormal" ) + " );" );
					target.Add( ( skipSlot ? string.Empty : "float3 " ) + "n" + slot + " = ( " + axis + " == 0 ) ? tn" + slot + ".zyx : ( ( " + axis + " == 1 ) ? tn" + slot + ".xzy : tn" + slot + ".xyz );" );
				}
				if ( m_skipLowWeights )
				{
					body.Add( "float3 nMe = 0;" );
					AddWeightBranch( body, weightMe, meBranch );
				}
			}
		}

		// Builds the Custom projection's body from the Mapping struct. Its Projection picks the Biplanar or the
		// Triplanar blend of the given weights, so every fetch takes explicit gradients, or mip 0 in the vertex stage.
		private void GenerateMappedBody( ref MasterNodeDataCollector dataCollector, ParentGraph outsideGraph, bool isVertex, bool legacyTop, bool legacyMid, bool legacyBot, bool scaleNormals, StructDefinitionData definition, List<string> body, ref string headerID, ref string samplers, ref string extraArguments )
		{
			// @diogo: only the fragment body takes derivatives, so the vertex body needs its own name
			headerID += OutputId + ( isVertex ? "Vert" : string.Empty );

			bool isCylindrical = m_selectedTriplanarType == TriplanarType.Cylindrical;
			MipType mappedMip = isVertex ? MipType.MipLevel : MipType.Derivative;

			samplers = GeneratorUtils.GetPropertyDeclaraction( "topTexMap", m_topTexPort.DataType, ", ", legacyTop ) + "float4 topST, " + GeneratorUtils.GetSamplerDeclaraction( "samplertopTexMap", m_topTexPort.DataType, ", ", legacyTop );
			if ( isCylindrical )
			{
				samplers += GeneratorUtils.GetPropertyDeclaraction( "midTexMap", m_midTexPort.DataType, ", ", legacyMid ) + "float4 midST, " + GeneratorUtils.GetSamplerDeclaraction( "samplermidTexMap", m_midTexPort.DataType, ", ", legacyMid );
				samplers += GeneratorUtils.GetPropertyDeclaraction( "botTexMap", m_botTexPort.DataType, ", ", legacyBot ) + "float4 botST, " + GeneratorUtils.GetSamplerDeclaraction( "samplerbotTexMap", m_botTexPort.DataType, ", ", legacyBot );
				extraArguments = ", {7}, {8}";
			}
			samplers += definition.CodeName + " mapping, ";

			// @diogo: the asset's field order is UVX, UVY, UVZ, Weights, Projection, Position, Normal, Space
			string[] fields = new string[ 7 ];
			for ( int i = 0; i < fields.Length; i++ )
			{
				fields[ i ] = "mapping." + definition.Fields[ i ].Name;
			}

			string[] axes = { "X", "Y", "Z" };
			// @diogo: the producer's normal replaces the node's own, so the flips and reorientation follow its space
			body.Add( "worldNormal = " + fields[ 6 ] + ";" );
			body.Add( "float3 nsign = sign( worldNormal );" );
			for ( int i = 0; i < axes.Length; i++ )
			{
				body.Add( "float2 uv" + axes[ i ] + " = " + fields[ i ] + ";" );
			}
			body.Add( "float3 projNormal = " + fields[ 3 ] + ";" );
			if ( !isVertex )
			{
				for ( int i = 0; i < axes.Length; i++ )
				{
					body.Add( "float2 dx" + axes[ i ] + " = ddx( uv" + axes[ i ] + " ); float2 dy" + axes[ i ] + " = ddy( uv" + axes[ i ] + " );" );
				}
				dataCollector.NotifyDivergenceHazard( UniqueId );
			}
			body.Add( m_normalCorrection ? "float3 blended = 0;" : "float4 blended = 0;" );

			List<string> biplanar = new List<string>();
			biplanar.Add( "int ma = ( projNormal.x > projNormal.y && projNormal.x > projNormal.z ) ? 0 : ( ( projNormal.y > projNormal.z ) ? 1 : 2 );" );
			biplanar.Add( "int mi = ( projNormal.x <= projNormal.y && projNormal.x <= projNormal.z ) ? 0 : ( ( projNormal.y <= projNormal.z ) ? 1 : 2 );" );
			biplanar.Add( "int me = 3 - ma - mi;" );
			string[] slots = { "Ma", "Me" };
			string[] slotAxes = { "ma", "me" };
			for ( int i = 0; i < slots.Length; i++ )
			{
				string slot = slots[ i ];
				string axis = slotAxes[ i ];
				biplanar.Add( "float2 uv" + slot + " = " + PickVar( axis, "uv" ) + ";" );
				if ( !isVertex )
				{
					biplanar.Add( "float2 dx" + slot + " = " + PickVar( axis, "dx" ) + ";" );
					biplanar.Add( "float2 dy" + slot + " = " + PickVar( axis, "dy" ) + ";" );
				}
				if ( m_normalCorrection )
				{
					biplanar.Add( "float2 sign" + slot + " = ( " + axis + " == 0 ) ? float2( nsign.x, 1.0 ) : ( ( " + axis + " == 1 ) ? float2( nsign.y, 1.0 ) : float2( -nsign.z, 1.0 ) );" );
				}
			}
			biplanar.Add( "float wMa = " + Pick1( "ma", "projNormal" ) + ";" );
			biplanar.Add( "float wMe = " + Pick1( "me", "projNormal" ) + ";" );
			AddBiplanarSlots( ref dataCollector, outsideGraph, isVertex, legacyTop, legacyMid, legacyBot, scaleNormals, biplanar, string.Empty, "wMe" );
			biplanar.Add( m_normalCorrection ? "blended = nMa * wMa + nMe * wMe;" : "blended = sampleMa * wMa + sampleMe * wMe;" );

			List<string> triplanar = new List<string>();
			List<string> signs = new List<string>();
			if ( m_normalCorrection )
			{
				ConvertListTo( dataCollector, scaleNormals, scaleNormals ? m_functionSamplingBodySignsSphereScale : m_functionSamplingBodySignsSphere, signs );
				if ( isCylindrical )
				{
					ConvertListTo( dataCollector, scaleNormals, scaleNormals ? m_functionSamplingBodySignsCylinderScale : m_functionSamplingBodySignsCylinder, signs );
				}
			}

			// @diogo: Skip only branches here; cutting the given weights again would drift from the producer's march
			string[] planes;
			string[] weights;
			string[] samples;
			int[] signOrder;
			if ( !isCylindrical )
			{
				planes = new string[] { "xNorm", "yNorm", "zNorm" };
				weights = new string[] { "projNormal.x", "projNormal.y", "projNormal.z" };
				samples = new string[]
				{
					SampleCall( ref dataCollector, outsideGraph, isVertex, mappedMip, m_topTexPort, "topTexMap", "topST", "x", legacyTop, "X", string.Empty ),
					SampleCall( ref dataCollector, outsideGraph, isVertex, mappedMip, m_topTexPort, "topTexMap", "topST", "x", legacyTop, "Y", string.Empty ),
					SampleCall( ref dataCollector, outsideGraph, isVertex, mappedMip, m_topTexPort, "topTexMap", "topST", "x", legacyTop, "Z", string.Empty )
				};
				signOrder = new int[] { 0, 1, 2 };
			}
			else
			{
				triplanar.AddRange( m_functionSamplingBodyNegProj );
				planes = new string[] { "xNorm", "yNorm", "yNormN", "zNorm" };
				weights = new string[] { "projNormal.x", "projNormal.y", "negProjNormalY", "projNormal.z" };
				samples = new string[]
				{
					SampleCall( ref dataCollector, outsideGraph, isVertex, mappedMip, m_midTexPort, "midTexMap", "midST", "y", legacyMid, "X", string.Empty ),
					SampleCall( ref dataCollector, outsideGraph, isVertex, mappedMip, m_topTexPort, "topTexMap", "topST", "x", legacyTop, "Y", string.Empty ),
					SampleCall( ref dataCollector, outsideGraph, isVertex, mappedMip, m_botTexPort, "botTexMap", "botST", "z", legacyBot, "Y", string.Empty ),
					SampleCall( ref dataCollector, outsideGraph, isVertex, mappedMip, m_midTexPort, "midTexMap", "midST", "y", legacyMid, "Z", string.Empty )
				};
				// @diogo: the sign lists hold x, y, z, then the bottom y
				signOrder = new int[] { 0, 1, 3, 2 };
			}

			string declarations = string.Empty;
			string blend = string.Empty;
			for ( int i = 0; i < planes.Length; i++ )
			{
				declarations += ( ( i > 0 ) ? " " : string.Empty ) + "half4 " + planes[ i ] + ( m_skipLowWeights ? " = 0;" : ";" );
				blend += ( ( i > 0 ) ? " + " : string.Empty ) + planes[ i ] + ( m_normalCorrection ? ".xyz" : string.Empty ) + " * " + weights[ i ];
			}
			triplanar.Add( declarations );
			for ( int i = 0; i < planes.Length; i++ )
			{
				List<string> planeLines = new List<string>() { planes[ i ] + " = " + samples[ i ] + ";" };
				if ( m_normalCorrection )
				{
					planeLines.Add( signs[ signOrder[ i ] ] );
				}

				if ( m_skipLowWeights )
				{
					AddWeightBranch( triplanar, weights[ i ], planeLines );
				}
				else
				{
					triplanar.AddRange( planeLines );
				}
			}
			triplanar.Add( "blended = " + blend + ";" );

			AddBlock( body, "UNITY_BRANCH if ( " + fields[ 4 ] + " == 1 )", biplanar );
			AddBlock( body, "else", triplanar );
			// @diogo: a zeroed Mapping, or Skip's cut, can leave every weight zero, which normalize would divide by
			body.Add( m_normalCorrection ? "return blended * rsqrt( max( dot( blended, blended ), 1e-12 ) );" : "return blended;" );
		}

		// The Coords input's value, or a zeroed struct while it is unwired or wired to a value it cannot take.
		private string GenerateMappingValue( ref MasterNodeDataCollector dataCollector, string codeName )
		{
			string value = "( " + codeName + " )0";
			OutputPort source = m_mappingPort.IsConnected ? m_mappingPort.GetOutputConnection( 0 ) : null;
			if ( source == null )
			{
				UIUtils.ShowMessage( UniqueId, MappingUnconnectedWarning, MessageSeverity.Warning );
			}
			else if ( source.DataType != WirePortDataType.STRUCT && source.DataType != WirePortDataType.OBJECT )
			{
				UIUtils.ShowMessage( UniqueId, NonStructMappingError, MessageSeverity.Error );
			}
			else if ( source.DataType == WirePortDataType.STRUCT && !string.IsNullOrEmpty( source.StructName ) && !source.StructName.Equals( codeName ) )
			{
				UIUtils.ShowMessage( UniqueId, string.Format( MismatchedMappingError, codeName, source.StructName ), MessageSeverity.Error );
			}
			else
			{
				value = m_mappingPort.GeneratePortInstructions( ref dataCollector );
			}
			return value;
		}

		private string SampleCall( ref MasterNodeDataCollector dataCollector, ParentGraph outsideGraph, bool isVertex, MipType biplanarMip, InputPort texPort, string texName, string stName, string indexComp, bool legacy, string slot, string tilingPrefix )
		{
			string uv = tilingPrefix + "uv" + slot + " * " + stName + ".xy + " + stName + ".zw";
			if ( texPort.DataType == WirePortDataType.SAMPLER2DARRAY )
			{
				uv = outsideGraph.IsSRP ? uv + ", index." + indexComp : "float3( " + uv + ", index." + indexComp + " )";
			}

			string result = string.Empty;
			if ( isVertex )
			{
				result = GeneratorUtils.GenerateSamplingCall( ref dataCollector, texPort.DataType, texName, "sampler" + texName, uv, legacy, biplanarMip, "0" );
			}
			else
			{
				result = GeneratorUtils.GenerateSamplingCall( ref dataCollector, texPort.DataType, texName, "sampler" + texName, uv, legacy, biplanarMip, tilingPrefix + "dx" + slot + " * " + stName + ".xy", tilingPrefix + "dy" + slot + " * " + stName + ".xy" );
			}
			return result;
		}

		private static string Pick2( string axis, string v )
		{
			return "( ( " + axis + " == 0 ) ? " + v + ".zy : ( ( " + axis + " == 1 ) ? " + v + ".xz : " + v + ".xy ) )";
		}

		private static string Pick1( string axis, string v )
		{
			return "( ( " + axis + " == 0 ) ? " + v + ".x : ( ( " + axis + " == 1 ) ? " + v + ".y : " + v + ".z ) )";
		}

		// Selects among the per-axis locals vX, vY and vZ.
		private static string PickVar( string axis, string v )
		{
			return "( ( " + axis + " == 0 ) ? " + v + "X : ( ( " + axis + " == 1 ) ? " + v + "Y : " + v + "Z ) )";
		}

		public override void UpdateMaterial( Material mat )
		{
			base.UpdateMaterial( mat );
			m_topTexture.OnPropertyNameChanged();
			if( mat.HasProperty( m_topTexture.PropertyName ) && !InsideShaderFunction )
			{
				mat.SetTexture( m_topTexture.PropertyName, m_topTexture.MaterialValue );
			}

			m_midTexture.OnPropertyNameChanged();
			if( mat.HasProperty( m_midTexture.PropertyName ) && !InsideShaderFunction )
			{
				mat.SetTexture( m_midTexture.PropertyName, m_midTexture.MaterialValue );
			}

			m_botTexture.OnPropertyNameChanged();
			if( mat.HasProperty( m_botTexture.PropertyName ) && !InsideShaderFunction )
			{
				mat.SetTexture( m_botTexture.PropertyName, m_botTexture.MaterialValue );
			}
		}

		public void SetDelayedMaterialMode( Material mat )
		{
			m_topTexture.SetMaterialMode( mat, false );
			if( mat.HasProperty( m_topTexture.PropertyName ) )
			{
				m_topTexture.MaterialValue = mat.GetTexture( m_topTexture.PropertyName );
			}

			m_midTexture.SetMaterialMode( mat, false );
			if( mat.HasProperty( m_midTexture.PropertyName ) )
			{
				m_midTexture.MaterialValue = mat.GetTexture( m_midTexture.PropertyName );
			}

			m_botTexture.SetMaterialMode( mat, false );
			if( mat.HasProperty( m_botTexture.PropertyName ) )
			{
				m_botTexture.MaterialValue = mat.GetTexture( m_botTexture.PropertyName );
			}
		}

		public override void ForceUpdateFromMaterial( Material material )
		{
			base.ForceUpdateFromMaterial( material );
			if( material.HasProperty( m_topTexture.PropertyName ) )
			{
				m_topTexture.MaterialValue = material.GetTexture( m_topTexture.PropertyName );
				PreviewIsDirty = true;
			}

			if( material.HasProperty( m_midTexture.PropertyName ) )
			{
				m_midTexture.MaterialValue = material.GetTexture( m_midTexture.PropertyName );
				PreviewIsDirty = true;
			}

			if( material.HasProperty( m_botTexture.PropertyName ) )
			{
				m_botTexture.MaterialValue = material.GetTexture( m_botTexture.PropertyName );
				PreviewIsDirty = true;
			}
		}

		public override void ReadFromString( ref string[] nodeParams )
		{
			base.ReadFromString( ref nodeParams );
			m_selectedTriplanarType = (TriplanarType)Enum.Parse( typeof( TriplanarType ), GetCurrentParam( ref nodeParams ) );
			m_selectedTriplanarSpace = (TriplanarSpace)Enum.Parse( typeof( TriplanarSpace ), GetCurrentParam( ref nodeParams ) );
			m_normalCorrection = Convert.ToBoolean( GetCurrentParam( ref nodeParams ) );

			m_tempTopInspectorName = GetCurrentParam( ref nodeParams );
			m_tempTopName = GetCurrentParam( ref nodeParams );
			m_tempTopDefaultValue = (TexturePropertyValues)Enum.Parse( typeof( TexturePropertyValues ), GetCurrentParam( ref nodeParams ) );
			m_tempTopOrderIndex = Convert.ToInt32( GetCurrentParam( ref nodeParams ) );
			m_tempTopDefaultTexture = AssetDatabase.LoadAssetAtPath<Texture2D>( GetCurrentParam( ref nodeParams ) );

			m_tempMidInspectorName = GetCurrentParam( ref nodeParams );
			m_tempMidName = GetCurrentParam( ref nodeParams );
			m_tempMidDefaultValue = (TexturePropertyValues)Enum.Parse( typeof( TexturePropertyValues ), GetCurrentParam( ref nodeParams ) );
			m_tempMidOrderIndex = Convert.ToInt32( GetCurrentParam( ref nodeParams ) );
			m_tempMidDefaultTexture = AssetDatabase.LoadAssetAtPath<Texture2D>( GetCurrentParam( ref nodeParams ) );

			m_tempBotInspectorName = GetCurrentParam( ref nodeParams );
			m_tempBotName = GetCurrentParam( ref nodeParams );
			m_tempBotDefaultValue = (TexturePropertyValues)Enum.Parse( typeof( TexturePropertyValues ), GetCurrentParam( ref nodeParams ) );
			m_tempBotOrderIndex = Convert.ToInt32( GetCurrentParam( ref nodeParams ) );
			m_tempBotDefaultTexture = AssetDatabase.LoadAssetAtPath<Texture2D>( GetCurrentParam( ref nodeParams ) );

			if( UIUtils.CurrentShaderVersion() > 6102 )
				m_propertyInspectorName = GetCurrentParam( ref nodeParams );

			if( UIUtils.CurrentShaderVersion() <= 18301 )
				Convert.ToBoolean( GetCurrentParam( ref nodeParams ) );

			if( UIUtils.CurrentShaderVersion() > 18201 )
				m_normalSpace = (ViewSpace)Enum.Parse( typeof( ViewSpace ), GetCurrentParam( ref nodeParams ) );

			// @diogo: the name check keeps 19916 preview saves without these fields loading, since port data follows
			if ( UIUtils.CurrentShaderVersion() >= 19916 && m_currentReadParamIdx < nodeParams.Length && Enum.IsDefined( typeof( TriplanarProjection ), nodeParams[ m_currentReadParamIdx ] ) )
			{
				m_projection = ( TriplanarProjection )Enum.Parse( typeof( TriplanarProjection ), GetCurrentParam( ref nodeParams ) );
				m_skipLowWeights = Convert.ToBoolean( GetCurrentParam( ref nodeParams ) );
			}

			SetTitleText( m_propertyInspectorName );
			UpdateProjectionSubtitle();

			ConfigurePorts();
		}

		public override void RefreshExternalReferences()
		{
			base.RefreshExternalReferences();

			Init();

			ReadPropertiesData();

			ConfigurePorts();
		}

		public override void WriteToString( ref string nodeInfo, ref string connectionsInfo )
		{
			base.WriteToString( ref nodeInfo, ref connectionsInfo );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_selectedTriplanarType );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_selectedTriplanarSpace );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_normalCorrection );

			IOUtils.AddFieldValueToString( ref nodeInfo, m_topTexture.PropertyInspectorName );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_topTexture.PropertyName );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_topTexture.DefaultTextureValue );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_topTexture.OrderIndex.ToString() );
			IOUtils.AddFieldValueToString( ref nodeInfo, ( m_topTexture.DefaultValue != null ) ? AssetDatabase.GetAssetPath( m_topTexture.DefaultValue ) : Constants.NoStringValue );

			IOUtils.AddFieldValueToString( ref nodeInfo, m_midTexture.PropertyInspectorName );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_midTexture.PropertyName );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_midTexture.DefaultTextureValue );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_midTexture.OrderIndex.ToString() );
			IOUtils.AddFieldValueToString( ref nodeInfo, ( m_midTexture.DefaultValue != null ) ? AssetDatabase.GetAssetPath( m_midTexture.DefaultValue ) : Constants.NoStringValue );

			IOUtils.AddFieldValueToString( ref nodeInfo, m_botTexture.PropertyInspectorName );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_botTexture.PropertyName );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_botTexture.DefaultTextureValue );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_botTexture.OrderIndex.ToString() );
			IOUtils.AddFieldValueToString( ref nodeInfo, ( m_botTexture.DefaultValue != null ) ? AssetDatabase.GetAssetPath( m_botTexture.DefaultValue ) : Constants.NoStringValue );

			IOUtils.AddFieldValueToString( ref nodeInfo, m_propertyInspectorName );

			//IOUtils.AddFieldValueToString( ref nodeInfo, m_arraySupport );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_normalSpace );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_projection );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_skipLowWeights );
		}
	}
}
