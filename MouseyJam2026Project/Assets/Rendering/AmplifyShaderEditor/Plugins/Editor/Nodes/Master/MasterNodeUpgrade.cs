// Amplify Shader Editor - Visual Shader Editing Tool
// Copyright (c) Amplify Creations, Lda <info@amplify.pt>

using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace AmplifyShaderEditor
{
	public enum UpgradeLighting
	{
		Unlit,
		Metallic,
		Specular,
		BlinnPhong,
		Lambert,
		Custom
	}

	public enum UpgradeBlend
	{
		Alpha,
		Premultiply,
		Additive,
		Multiply,
		Translucent,
		Custom
	}

	// Carries a master node's wires and settings across a shader type or template change
	[NoAutoStaticsCleanup]
	public class MasterNodeUpgrade
	{
		private class Wire
		{
			public string Name;
			public string LinkId;
			// Null on the main master node
			public string PassName;
			public OutputPort Output;
			public bool Restored;
		}

		private struct Fallback
		{
			public string Source;
			public string Target;
			// Null when the pair is an exact match that needs no mention
			public string Note;

			public Fallback( string source, string target, string note )
			{
				Source = source;
				Target = target;
				Note = note;
			}
		}

		// Names of the same master input across Surface, Legacy, URP and HDRP; the first one is the canonical name
		private static readonly string[][] PortAliases =
		{
			new string[] { "Albedo", "Base Color" },
			new string[] { "Smoothness", "Gloss" },
			new string[] { "Occlusion", "Ambient Occlusion" },
			new string[] { "Alpha", "Opacity" },
			new string[] { "Vertex Offset", "Vertex Position", "Local Vertex Offset", "Local Vertex Position" },
			new string[] { "Vertex Normal", "Local Vertex Normal" },
			new string[] { "Vertex Tangent", "Local Vertex Tangent" },
			new string[] { "Refraction Index", "Refraction" }
		};

		private const string AlbedoPort = "Albedo";
		private const string ColorPort = "Color";
		private const string EmissionPort = "Emission";
		private const string AlphaPort = "Alpha";
		private const string OpacityMaskPort = "Opacity Mask";
		private const string CustomLightingPort = "Custom Lighting";
		private const string AlphaClipThresholdPort = "Alpha Clip Threshold";

		private static readonly string[] WorkflowOption = { "Workflow" };
		private static readonly string[] MaterialTypeOption = { "Material Type" };
		private static readonly string[] LightingModelOption = { "Lighting Model" };
		private static readonly string[] SurfaceOption = { "Surface", "Surface Type" };
		private static readonly string[] BlendOption = { "Blend", "Blending Mode" };
		private static readonly string[] AlphaClippingOption = { "Alpha Clipping" };
		private static readonly string[] DoubleSidedOption = { "Double-Sided" };
		private static readonly string[] CullModeOption = { "Cull Mode" };
		private static readonly string[] CastShadowsOption = { "Cast Shadows" };
		private static readonly string[] ReceiveShadowsOption = { "Receive Shadows" };
		private static readonly string[] VertexPositionOption = { "Vertex Position" };
		private static readonly string[] TessellationOption = { "Tessellation" };
		private static readonly string[] ExtraPrePassOption = { "Extra Pre Pass" };

		private static Dictionary<string, string> m_canonicalNames;

		private List<Wire> m_wires = new List<Wire>();
		private bool m_translate;
		private bool m_hasSettings;

		private UpgradeLighting? m_lighting;
		private bool? m_transparent;
		private UpgradeBlend? m_blend;
		private bool? m_alphaClip;
		private float? m_alphaClipValue;
		private CullMode? m_cullMode;
		private bool? m_castShadows;
		private bool? m_receiveShadows;
		private bool? m_absoluteVertex;
		private bool? m_tessellation;
		private bool? m_extraPrePass;
		// Enum values, -1 when the source leaves them at their default
		private int m_zWrite = -1;
		private int m_zTest = -1;

		private List<string> m_inexactWires = new List<string>();
		private List<string> m_droppedWires = new List<string>();
		private List<string> m_settingNotes = new List<string>();

		// translate is false when a template is only being rebuilt on load, where the main master node's
		// wires are restored by name alone and nothing else is touched
		public static MasterNodeUpgrade Capture( ParentGraph graph, bool translate )
		{
			MasterNodeUpgrade upgrade = null;
			// @diogo: carrying over is best effort, a failure here must never block the replacement itself
			try
			{
				MasterNode master = graph.CurrentMasterNode;
				if ( master != null )
				{
					upgrade = new MasterNodeUpgrade();
					upgrade.m_translate = translate;
					upgrade.CaptureWires( master, null );
					if ( translate )
					{
						if ( master is TemplateMultiPassMasterNode templateMaster )
						{
							List<TemplateMultiPassMasterNode> passNodes = graph.MultiPassMasterNodes.NodesList;
							for ( int i = 0; i < passNodes.Count; i++ )
							{
								if ( passNodes[ i ] != master )
								{
									upgrade.CaptureWires( passNodes[ i ], passNodes[ i ].OriginalPassName );
								}
							}

							upgrade.CaptureSettings( graph, templateMaster );
						}
						else if ( master is StandardSurfaceOutputNode surfaceMaster )
						{
							upgrade.CaptureSettings( surfaceMaster );
						}
					}
				}
			}
			catch ( Exception e )
			{
				upgrade = null;
				Debug.LogWarning( "[AmplifyShaderEditor] Connections and settings could not be carried over to the new shader type: " + e );
			}
			return upgrade;
		}

		public void Apply( ParentGraph graph )
		{
			MasterNode master = graph.CurrentMasterNode;
			if ( master == null )
			{
				return;
			}

			graph.ParentWindow.BeginSuppressUndoRegistration();
			try
			{
				if ( m_translate && m_hasSettings )
				{
					if ( master is StandardSurfaceOutputNode surfaceMaster )
					{
						ApplySettings( surfaceMaster );
					}
					else if ( master is TemplateMultiPassMasterNode templateMaster )
					{
						ApplySettings( graph, templateMaster );
					}
				}

				RestoreWires( graph, master );
			}
			catch ( Exception e )
			{
				Debug.LogWarning( "[AmplifyShaderEditor] Connections and settings were only partly carried over to the new shader type: " + e );
			}
			finally
			{
				graph.ParentWindow.EndSuppressUndoRegistration();
			}

			if ( m_translate && HasReport )
			{
				string report = Report;
				if ( Application.isBatchMode )
				{
					Debug.Log( report );
				}
				else
				{
					// @diogo: a modal dialog opened mid-OnGUI wipes the IMGUI layout stack
					EditorApplication.delayCall += () => EditorUtility.DisplayDialog( "Shader Type Changed", report, "OK" );
				}
			}
		}

		public bool HasReport { get { return m_inexactWires.Count > 0 || m_droppedWires.Count > 0 || m_settingNotes.Count > 0; } }

		public string Report
		{
			get
			{
				StringBuilder report = new StringBuilder();
				report.Append( "Connections and settings were carried over to the new shader type. Not all of them match exactly:\n" );
				AppendReportSection( report, "Connections now feeding a different input", m_inexactWires );
				AppendReportSection( report, "Connections that were dropped", m_droppedWires );
				AppendReportSection( report, "Settings", m_settingNotes );
				return report.ToString();
			}
		}

		private static void AppendReportSection( StringBuilder report, string title, List<string> entries )
		{
			if ( entries.Count > 0 )
			{
				report.Append( "\n" ).Append( title ).Append( ":\n" );
				for ( int i = 0; i < entries.Count; i++ )
				{
					report.Append( "  - " ).Append( entries[ i ] ).Append( "\n" );
				}
			}
		}

		private void CaptureWires( MasterNode node, string passName )
		{
			for ( int i = 0; i < node.InputPorts.Count; i++ )
			{
				InputPort port = node.InputPorts[ i ];
				// @diogo: a wire left on a port its options hide is inactive, carrying it over would switch options to revive it
				if ( port.IsConnected && port.Visible )
				{
					OutputPort output = port.GetOutputConnection();
					if ( output != null )
					{
						Wire wire = new Wire();
						wire.Name = port.Name;
						wire.LinkId = port.ExternalLinkId;
						wire.PassName = passName;
						wire.Output = output;
						m_wires.Add( wire );
					}
				}
			}
		}

		private void CaptureSettings( StandardSurfaceOutputNode master )
		{
			m_hasSettings = true;
			switch ( master.CurrentLightingModel )
			{
				case StandardShaderLightModel.Standard: m_lighting = UpgradeLighting.Metallic; break;
				case StandardShaderLightModel.StandardSpecular: m_lighting = UpgradeLighting.Specular; break;
				case StandardShaderLightModel.Lambert: m_lighting = UpgradeLighting.Lambert; break;
				case StandardShaderLightModel.BlinnPhong: m_lighting = UpgradeLighting.BlinnPhong; break;
				case StandardShaderLightModel.Unlit: m_lighting = UpgradeLighting.Unlit; break;
				case StandardShaderLightModel.CustomLighting: m_lighting = UpgradeLighting.Custom; break;
			}

			AlphaMode alphaMode = master.CurrentAlphaMode;
			switch ( alphaMode )
			{
				case AlphaMode.Opaque:
				{
					m_transparent = false;
					m_alphaClip = false;
				}
				break;
				case AlphaMode.Masked:
				{
					m_transparent = false;
					m_alphaClip = true;
				}
				break;
				case AlphaMode.Transparent:
				{
					m_transparent = true;
					m_alphaClip = false;
					m_blend = UpgradeBlend.Alpha;
				}
				break;
				case AlphaMode.Premultiply:
				{
					m_transparent = true;
					m_alphaClip = false;
					m_blend = UpgradeBlend.Premultiply;
				}
				break;
				case AlphaMode.Translucent:
				{
					m_transparent = true;
					m_alphaClip = false;
					m_blend = UpgradeBlend.Translucent;
				}
				break;
				case AlphaMode.Custom:
				{
					InputPort opacity = master.GetInputPortByName( "Opacity" );
					InputPort opacityMask = master.GetInputPortByName( OpacityMaskPort );
					m_transparent = opacity != null && opacity.IsConnected;
					m_alphaClip = opacityMask != null && opacityMask.IsConnected;
					m_blend = UpgradeBlend.Custom;
				}
				break;
			}

			m_alphaClipValue = master.OpacityMaskClipValue;
			m_cullMode = master.CurrentCullMode;
			m_castShadows = master.CastShadows;
			m_receiveShadows = master.ReceiveShadows;
			m_absoluteVertex = master.CurrentVertexMode == VertexMode.Absolute;
			m_tessellation = master.TessellationEnabled;

			// @diogo: Surface shaders only emit their depth settings in these two modes
			if ( alphaMode == AlphaMode.Opaque || alphaMode == AlphaMode.Custom )
			{
				m_zWrite = master.ZBufferHelper.ZWriteIndex - 1;
				m_zTest = master.ZBufferHelper.ZTestIndex - 1;
			}
		}

		private void CaptureSettings( ParentGraph graph, TemplateMultiPassMasterNode master )
		{
			m_hasSettings = true;

			string workflow = OptionValue( FindOption( master, WorkflowOption ) );
			string materialType = OptionValue( FindOption( master, MaterialTypeOption ) );
			if ( OptionValue( FindOption( master, LightingModelOption ) ) == "Simple" )
			{
				m_lighting = UpgradeLighting.BlinnPhong;
			}
			else if ( workflow != null && Enum.IsDefined( typeof( UpgradeLighting ), workflow ) )
			{
				m_lighting = (UpgradeLighting)Enum.Parse( typeof( UpgradeLighting ), workflow );
			}
			else if ( materialType != null )
			{
				m_lighting = ( materialType == "Specular Color" ) ? UpgradeLighting.Specular : UpgradeLighting.Metallic;
			}
			else if ( FindPort( master, AlbedoPort, false ) != null )
			{
				m_lighting = UpgradeLighting.Metallic;
			}
			else
			{
				m_lighting = UpgradeLighting.Unlit;
			}

			string surface = OptionValue( FindOption( master, SurfaceOption ) );
			if ( surface != null )
			{
				m_transparent = surface == "Transparent";
			}

			string blend = OptionValue( FindOption( master, BlendOption ) );
			if ( blend != null && Enum.IsDefined( typeof( UpgradeBlend ), blend ) )
			{
				m_blend = (UpgradeBlend)Enum.Parse( typeof( UpgradeBlend ), blend );
			}

			string alphaClipping = OptionValue( FindOption( master, AlphaClippingOption ) );
			if ( alphaClipping != null )
			{
				m_alphaClip = alphaClipping != "Force Off";
				InputPort threshold = master.GetInputPortByName( AlphaClipThresholdPort );
				if ( threshold != null && !threshold.IsConnected )
				{
					m_alphaClipValue = threshold.FloatInternalData;
				}
			}

			string doubleSided = OptionValue( FindOption( master, DoubleSidedOption ) );
			if ( doubleSided != null )
			{
				if ( doubleSided == "Disabled" || doubleSided == "false" )
				{
					TemplateCullModeModule cullModule = master.SubShaderModule.CullModeHelper.ValidData ? master.SubShaderModule.CullModeHelper : master.PassModule.CullModeHelper;
					TemplateOptionUIItem cullOption = FindOption( master, CullModeOption );
					bool cullFront = ( cullOption != null && cullOption.IsVisible ) ? OptionValue( cullOption ) == "Front" : ( cullModule.ValidData && cullModule.CurrentCullMode == CullMode.Front );
					m_cullMode = cullFront ? CullMode.Front : CullMode.Back;
				}
				else
				{
					m_cullMode = CullMode.Off;
				}
			}

			string castShadows = OptionValue( FindOption( master, CastShadowsOption ) );
			if ( castShadows != null )
			{
				m_castShadows = castShadows == "true";
			}

			string receiveShadows = OptionValue( FindOption( master, ReceiveShadowsOption ) );
			if ( receiveShadows != null )
			{
				m_receiveShadows = receiveShadows != "false" && receiveShadows != "Force Off";
			}

			string vertexPosition = OptionValue( FindOption( master, VertexPositionOption ) );
			if ( vertexPosition != null )
			{
				m_absoluteVertex = vertexPosition == "Absolute";
			}

			string tessellation = OptionValue( FindOption( master, TessellationOption ) );
			if ( tessellation != null )
			{
				m_tessellation = tessellation == "true";
			}

			string extraPrePass = OptionValue( FindOption( master, ExtraPrePassOption ) );
			if ( extraPrePass != null )
			{
				m_extraPrePass = extraPrePass == "true";
			}

			// @diogo: HDRP drives depth through material properties and its own options
			if ( graph.CurrentSRPType != TemplateSRPType.HDRP )
			{
				TemplateDepthModule depth = FindDepthModule( master );
				if ( depth != null )
				{
					if ( depth.ValidZWrite && !depth.ZWriteMode.Active )
					{
						m_zWrite = (int)depth.ZWriteModeValue;
					}

					if ( depth.ValidZTest && !depth.ZTestMode.Active )
					{
						m_zTest = (int)depth.ZTestModeValue;
					}
				}
			}
		}

		private void ApplySettings( StandardSurfaceOutputNode master )
		{
			StandardShaderLightModel lightModel = master.CurrentLightingModel;
			if ( m_lighting.HasValue )
			{
				switch ( m_lighting.Value )
				{
					case UpgradeLighting.Metallic: lightModel = StandardShaderLightModel.Standard; break;
					case UpgradeLighting.Specular: lightModel = StandardShaderLightModel.StandardSpecular; break;
					case UpgradeLighting.Lambert: lightModel = StandardShaderLightModel.Lambert; break;
					case UpgradeLighting.BlinnPhong: lightModel = StandardShaderLightModel.BlinnPhong; break;
					case UpgradeLighting.Unlit: lightModel = StandardShaderLightModel.Unlit; break;
					case UpgradeLighting.Custom: lightModel = StandardShaderLightModel.CustomLighting; break;
				}
			}

			bool alphaClip = m_alphaClip.HasValue && m_alphaClip.Value;
			AlphaMode alphaMode = master.CurrentAlphaMode;
			if ( m_transparent.HasValue )
			{
				if ( m_transparent.Value )
				{
					UpgradeBlend blend = m_blend.HasValue ? m_blend.Value : UpgradeBlend.Alpha;
					switch ( blend )
					{
						case UpgradeBlend.Alpha: alphaMode = AlphaMode.Transparent; break;
						case UpgradeBlend.Premultiply: alphaMode = AlphaMode.Premultiply; break;
						case UpgradeBlend.Translucent: alphaMode = AlphaMode.Translucent; break;
						default:
						{
							alphaMode = AlphaMode.Transparent;
							m_settingNotes.Add( "Blend \"" + blend + "\" has no Surface blend mode; using Transparent" );
						}
						break;
					}

					if ( alphaClip )
					{
						m_settingNotes.Add( "Alpha Clipping was turned off, a transparent Surface shader can't clip" );
					}
				}
				else
				{
					alphaMode = alphaClip ? AlphaMode.Masked : AlphaMode.Opaque;
				}
			}

			VertexMode vertexMode = master.CurrentVertexMode;
			if ( m_absoluteVertex.HasValue )
			{
				vertexMode = m_absoluteVertex.Value ? VertexMode.Absolute : VertexMode.Relative;
			}

			master.ApplyUpgradeSettings( lightModel, alphaMode,
				m_cullMode.HasValue ? m_cullMode.Value : master.CurrentCullMode,
				m_castShadows.HasValue ? m_castShadows.Value : master.CastShadows,
				m_receiveShadows.HasValue ? m_receiveShadows.Value : master.ReceiveShadows,
				vertexMode,
				m_alphaClipValue.HasValue ? m_alphaClipValue.Value : master.OpacityMaskClipValue );

			if ( m_tessellation.HasValue )
			{
				master.TessellationEnabled = m_tessellation.Value;
			}

			if ( m_extraPrePass.HasValue && m_extraPrePass.Value )
			{
				m_settingNotes.Add( "Extra Pre Pass isn't available on a Surface shader" );
			}

			if ( alphaMode == AlphaMode.Opaque )
			{
				if ( m_zWrite == (int)ZWriteMode.Off )
				{
					master.ZBufferHelper.ZWriteIndex = m_zWrite + 1;
				}

				if ( m_zTest >= 0 && m_zTest != (int)ZTestMode.LEqual )
				{
					master.ZBufferHelper.ZTestIndex = m_zTest + 1;
				}
			}
		}

		private void ApplySettings( ParentGraph graph, TemplateMultiPassMasterNode master )
		{
			bool targetIsLit = FindPort( master, AlbedoPort, false ) != null;

			if ( m_lighting.HasValue )
			{
				switch ( m_lighting.Value )
				{
					case UpgradeLighting.Metallic:
					{
						SetOption( master, WorkflowOption, "Metallic" );
					}
					break;
					case UpgradeLighting.Specular:
					{
						if ( !SetOption( master, WorkflowOption, "Specular" ) && !SetOption( master, MaterialTypeOption, "Specular Color" ) && targetIsLit )
						{
							m_settingNotes.Add( "The Specular workflow isn't available on this template" );
						}
					}
					break;
					case UpgradeLighting.BlinnPhong:
					case UpgradeLighting.Lambert:
					{
						if ( !SetOption( master, WorkflowOption, m_lighting.Value.ToString() ) )
						{
							if ( SetOption( master, LightingModelOption, "Simple" ) )
							{
								SetOption( master, WorkflowOption, "Specular" );
								m_settingNotes.Add( m_lighting.Value + " lighting became Lighting Model \"Simple\"" );
							}
							else if ( targetIsLit )
							{
								m_settingNotes.Add( m_lighting.Value + " lighting isn't available on this template; it uses its default lighting" );
							}
						}
					}
					break;
					case UpgradeLighting.Unlit:
					{
						if ( targetIsLit )
						{
							m_settingNotes.Add( "The shader was unlit; this template applies lighting" );
						}
					}
					break;
					case UpgradeLighting.Custom:
					{
						if ( targetIsLit )
						{
							m_settingNotes.Add( "Custom Lighting isn't supported by this template; it applies its own lighting" );
						}
					}
					break;
				}
			}

			if ( m_transparent.HasValue )
			{
				if ( SetOption( master, SurfaceOption, m_transparent.Value ? "Transparent" : "Opaque" ) )
				{
					if ( m_transparent.Value && m_blend.HasValue )
					{
						if ( m_blend.Value == UpgradeBlend.Custom )
						{
							m_settingNotes.Add( "Custom blend factors were not carried over; Blend was left at the template default" );
						}
						else if ( !SetOption( master, BlendOption, m_blend.Value.ToString() ) )
						{
							m_settingNotes.Add( "Blend \"" + m_blend.Value + "\" isn't available on this template; Blend was left at its default" );
						}
					}
				}
				else if ( m_transparent.Value )
				{
					m_settingNotes.Add( "A transparent surface isn't available on this template" );
				}
			}

			if ( m_alphaClip.HasValue )
			{
				if ( m_alphaClip.Value )
				{
					if ( SetOption( master, AlphaClippingOption, "Force On", "Material Toggle" ) )
					{
						InputPort threshold = master.GetInputPortByName( AlphaClipThresholdPort );
						if ( threshold != null && m_alphaClipValue.HasValue )
						{
							threshold.FloatInternalData = m_alphaClipValue.Value;
						}
					}
					else
					{
						m_settingNotes.Add( "Alpha Clipping isn't available on this template" );
					}
				}
				else
				{
					SetOption( master, AlphaClippingOption, "Force Off" );
				}
			}

			if ( m_cullMode.HasValue )
			{
				if ( m_cullMode.Value == CullMode.Off )
				{
					if ( !SetOption( master, DoubleSidedOption, "Enabled", "true" ) )
					{
						m_settingNotes.Add( "Double-Sided isn't available on this template" );
					}
				}
				else
				{
					SetOption( master, DoubleSidedOption, "Disabled", "false" );
					if ( m_cullMode.Value == CullMode.Front && !SetOption( master, CullModeOption, "Front" ) && !SetCullMode( graph, master, CullMode.Front ) )
					{
						m_settingNotes.Add( "Cull Front could not be set on this template" );
					}
				}
			}

			if ( m_castShadows.HasValue )
			{
				if ( !SetOption( master, CastShadowsOption, m_castShadows.Value ? "true" : "false" ) && !m_castShadows.Value )
				{
					m_settingNotes.Add( "Cast Shadows can't be turned off on this template" );
				}
			}

			if ( m_receiveShadows.HasValue )
			{
				bool applied;
				if ( m_receiveShadows.Value )
				{
					applied = SetOption( master, ReceiveShadowsOption, "true", "Material Toggle" );
				}
				else
				{
					applied = SetOption( master, ReceiveShadowsOption, "false", "Force Off" );
				}

				if ( !applied && !m_receiveShadows.Value && targetIsLit )
				{
					m_settingNotes.Add( "Receive Shadows can't be turned off on this template" );
				}
			}

			if ( m_absoluteVertex.HasValue )
			{
				if ( !SetOption( master, VertexPositionOption, m_absoluteVertex.Value ? "Absolute" : "Relative" ) && m_absoluteVertex.Value )
				{
					m_settingNotes.Add( "Absolute vertex positions aren't available on this template; the vertex input is now an offset" );
				}
			}

			if ( m_tessellation.HasValue )
			{
				if ( !SetOption( master, TessellationOption, m_tessellation.Value ? "true" : "false" ) && m_tessellation.Value )
				{
					m_settingNotes.Add( "Tessellation isn't available on this template" );
				}
			}

			if ( m_extraPrePass.HasValue )
			{
				if ( !SetOption( master, ExtraPrePassOption, m_extraPrePass.Value ? "true" : "false" ) && m_extraPrePass.Value )
				{
					m_settingNotes.Add( "Extra Pre Pass isn't available on this template" );
				}
			}

			if ( graph.CurrentSRPType != TemplateSRPType.HDRP )
			{
				TemplateDepthModule depth = FindDepthModule( master );
				if ( depth != null )
				{
					// @diogo: CustomEdited keeps the option replay on load from resetting these
					if ( m_zWrite >= 0 && depth.ValidZWrite && (int)depth.ZWriteModeValue != m_zWrite )
					{
						depth.ZWriteModeValue = (ZWriteMode)m_zWrite;
						depth.CustomEdited = true;
					}

					if ( m_zTest >= 0 && depth.ValidZTest && (int)depth.ZTestModeValue != m_zTest )
					{
						// @diogo: an untouched ZTest reads as -1 and already emits LEqual
						if ( (int)depth.ZTestModeValue >= 0 || m_zTest != (int)ZTestMode.LEqual )
						{
							depth.ZTestModeValue = (ZTestMode)m_zTest;
							depth.CustomEdited = true;
						}
					}
				}
			}
		}

		private void RestoreWires( ParentGraph graph, MasterNode master )
		{
			for ( int i = 0; i < m_wires.Count; i++ )
			{
				Wire wire = m_wires[ i ];
				MasterNode node = ( wire.PassName == null ) ? master : FindPassNode( graph, master, wire.PassName );
				// @diogo: a pass the new options leave off deletes its wires once they settle; skipping it gets them reported as dropped
				bool passIsOff = node is TemplateMultiPassMasterNode passNode && passNode.IsInvisible;
				if ( node != null && !passIsOff )
				{
					InputPort port = node.InputPorts.Find( x => x.Name == wire.Name );
					if ( m_translate && ( port == null || !port.Available ) )
					{
						port = FindPort( node, Canonical( wire.Name ), false );
					}

					// @diogo: link ids only mean the same input within one template, across templates they pair unrelated ports
					if ( port == null && !m_translate && !string.IsNullOrEmpty( wire.LinkId ) )
					{
						port = node.InputPorts.Find( x => x.ExternalLinkId == wire.LinkId );
					}

					TryConnect( node, port, wire, null );
				}
			}

			if ( m_translate )
			{
				List<Fallback> fallbacks = new List<Fallback>();
				fallbacks.Add( new Fallback( CustomLightingPort, ColorPort, null ) );
				if ( m_lighting.HasValue && m_lighting.Value == UpgradeLighting.Unlit )
				{
					fallbacks.Add( new Fallback( EmissionPort, ColorPort, null ) );
				}
				fallbacks.Add( new Fallback( AlbedoPort, ColorPort, "the new shader is unlit and has a single color input" ) );
				fallbacks.Add( new Fallback( EmissionPort, ColorPort, "the new shader is unlit and has a single color input" ) );
				fallbacks.Add( new Fallback( CustomLightingPort, EmissionPort, "it is now added on top of the template's own lighting" ) );
				fallbacks.Add( new Fallback( ColorPort, AlbedoPort, "the unlit color is now lit" ) );
				fallbacks.Add( new Fallback( ColorPort, EmissionPort, null ) );
				fallbacks.Add( new Fallback( OpacityMaskPort, AlphaPort, "it is now clipped against Alpha Clip Threshold" ) );
				fallbacks.Add( new Fallback( AlphaPort, OpacityMaskPort, "Opacity is locked while the Blend Mode is Masked" ) );

				for ( int f = 0; f < fallbacks.Count; f++ )
				{
					for ( int i = 0; i < m_wires.Count; i++ )
					{
						Wire wire = m_wires[ i ];
						if ( !wire.Restored && wire.PassName == null && Canonical( wire.Name ) == fallbacks[ f ].Source )
						{
							TryConnect( master, FindPort( master, fallbacks[ f ].Target, false ), wire, fallbacks[ f ] );
						}
					}
				}

				for ( int i = 0; i < m_wires.Count; i++ )
				{
					if ( !m_wires[ i ].Restored )
					{
						m_droppedWires.Add( ( m_wires[ i ].PassName == null ) ? m_wires[ i ].Name : m_wires[ i ].PassName + ": " + m_wires[ i ].Name );
					}
				}
			}
		}

		private void TryConnect( MasterNode node, InputPort port, Wire wire, Fallback? fallback )
		{
			if ( port != null && !port.Available && m_translate && !port.Visible && node is TemplateMultiPassMasterNode templateNode )
			{
				ExposePort( templateNode, port );
			}

			if ( port != null && port.Available && !port.IsConnected )
			{
				ParentNode outputNode = UIUtils.GetNode( wire.Output.NodeId );
				if ( outputNode != null )
				{
					port.ConnectTo( outputNode.UniqueId, wire.Output.PortId, wire.Output.DataType, false );
					wire.Output.ConnectTo( node.UniqueId, port.PortId, port.DataType, port.TypeLocked );

					node.OnInputPortConnected( port.PortId, outputNode.UniqueId, wire.Output.PortId );
					outputNode.OnOutputPortConnected( wire.Output.PortId, node.UniqueId, port.PortId );

					wire.Restored = true;
					if ( fallback.HasValue && fallback.Value.Note != null )
					{
						m_inexactWires.Add( wire.Name + " -> " + port.Name + ": " + fallback.Value.Note );
					}
				}
			}
		}

		// Selects the option item whose actions show the port, as picking it in the inspector would
		private void ExposePort( TemplateMultiPassMasterNode node, InputPort port )
		{
			bool exposed = ExposePort( node, node.SubShaderOptions.PassCustomOptionsUI, port );
			if ( !exposed )
			{
				ExposePort( node, node.PassOptions.PassCustomOptionsUI, port );
			}
		}

		private bool ExposePort( TemplateMultiPassMasterNode node, List<TemplateOptionUIItem> options, InputPort port )
		{
			for ( int i = 0; i < options.Count; i++ )
			{
				TemplateOptionsItem data = options[ i ].Options;
				if ( !options[ i ].IsVisible || data.Type != AseOptionsType.Option || data.ActionsPerOption == null || data.DisplayOptions == null )
				{
					continue;
				}

				for ( int optionIdx = 0; optionIdx < data.DisplayOptions.Length && optionIdx < data.ActionsPerOption.Rows.Length; optionIdx++ )
				{
					TemplateActionItem[] actions = ( data.ActionsPerOption.Rows[ optionIdx ] != null ) ? data.ActionsPerOption[ optionIdx ] : null;
					if ( actions == null )
					{
						continue;
					}

					for ( int actionIdx = 0; actionIdx < actions.Length; actionIdx++ )
					{
						TemplateActionItem action = actions[ actionIdx ];
						if ( action.ActionType != AseOptionsActionType.ShowPort )
						{
							continue;
						}

						bool passMatches = string.IsNullOrEmpty( action.PassName ) || action.PassName.Contains( node.OriginalPassName );
						bool portMatches = ( action.ActionDataIdx > -1 ) ? action.ActionDataIdx == port.PortId : ( action.ActionData == port.Name || action.ActionData == port.ExternalLinkId );
						if ( passMatches && portMatches )
						{
							options[ i ].SetOptionFromUser( optionIdx );
							if ( port.Visible )
							{
								m_settingNotes.Add( "\"" + data.Name.Trim() + "\" was set to \"" + data.DisplayOptions[ optionIdx ] + "\" to keep the " + port.Name + " connection" );
							}
							return port.Visible;
						}
					}
				}
			}
			return false;
		}

		private static string Canonical( string portName )
		{
			if ( m_canonicalNames == null )
			{
				m_canonicalNames = new Dictionary<string, string>();
				for ( int i = 0; i < PortAliases.Length; i++ )
				{
					for ( int j = 0; j < PortAliases[ i ].Length; j++ )
					{
						m_canonicalNames.Add( PortAliases[ i ][ j ], PortAliases[ i ][ 0 ] );
					}
				}
			}

			string canonical;
			if ( !m_canonicalNames.TryGetValue( portName, out canonical ) )
			{
				canonical = portName;
			}
			return canonical;
		}

		// Prefers a port that can take a wire right now over a hidden or locked one of the same meaning
		private static InputPort FindPort( MasterNode node, string canonicalName, bool onlyAvailable )
		{
			InputPort found = null;
			for ( int i = 0; i < node.InputPorts.Count; i++ )
			{
				InputPort port = node.InputPorts[ i ];
				if ( Canonical( port.Name ) == canonicalName )
				{
					if ( port.Available )
					{
						found = port;
						break;
					}
					else if ( found == null && !onlyAvailable )
					{
						found = port;
					}
				}
			}
			return found;
		}

		private static MasterNode FindPassNode( ParentGraph graph, MasterNode master, string passName )
		{
			MasterNode found = null;
			if ( master is TemplateMultiPassMasterNode )
			{
				List<TemplateMultiPassMasterNode> passNodes = graph.MultiPassMasterNodes.NodesList;
				for ( int i = 0; i < passNodes.Count; i++ )
				{
					if ( passNodes[ i ] != master && passNodes[ i ].OriginalPassName == passName )
					{
						found = passNodes[ i ];
						break;
					}
				}
			}
			return found;
		}

		private static TemplateOptionUIItem FindOption( TemplateMultiPassMasterNode node, string[] names )
		{
			TemplateOptionUIItem item = FindOption( node.SubShaderOptions.PassCustomOptionsUI, names );
			if ( item == null )
			{
				item = FindOption( node.PassOptions.PassCustomOptionsUI, names );
			}
			return item;
		}

		private static TemplateOptionUIItem FindOption( List<TemplateOptionUIItem> options, string[] names )
		{
			for ( int n = 0; n < names.Length; n++ )
			{
				for ( int i = 0; i < options.Count; i++ )
				{
					if ( options[ i ].Options.Type == AseOptionsType.Option && options[ i ].Options.Name.Trim() == names[ n ] )
					{
						return options[ i ];
					}
				}
			}
			return null;
		}

		private static string OptionValue( TemplateOptionUIItem item )
		{
			string value = null;
			if ( item != null && item.CurrentOption >= 0 && item.CurrentOption < item.Options.Options.Length )
			{
				value = item.Options.Options[ item.CurrentOption ];
			}
			return value;
		}

		// Picks the first of the given items the option has; false when the option or all the items are missing
		private static bool SetOption( TemplateMultiPassMasterNode node, string[] names, params string[] values )
		{
			TemplateOptionUIItem item = FindOption( node, names );
			if ( item != null && item.Options.DisplayOptions != null )
			{
				for ( int i = 0; i < values.Length; i++ )
				{
					int idx = Array.IndexOf( item.Options.DisplayOptions, values[ i ] );
					if ( idx >= 0 )
					{
						if ( item.IsVisible )
						{
							item.SetOptionFromUser( idx );
						}
						else
						{
							item.CurrentOptionIdx = idx;
						}
						return true;
					}
				}
			}
			return false;
		}

		private static bool SetCullMode( ParentGraph graph, TemplateMultiPassMasterNode master, CullMode cullMode )
		{
			bool applied = false;
			// @diogo: HDRP drives culling through material properties
			if ( graph.CurrentSRPType != TemplateSRPType.HDRP )
			{
				if ( master.SubShaderModule.CullModeHelper.ValidData )
				{
					master.SubShaderModule.CullModeHelper.CurrentCullMode = cullMode;
					master.SubShaderModule.CullModeHelper.CustomEdited = true;
					applied = true;
				}

				if ( master.PassModule.CullModeHelper.ValidData )
				{
					master.PassModule.CullModeHelper.CurrentCullMode = cullMode;
					master.PassModule.CullModeHelper.CustomEdited = true;
					applied = true;
				}
			}
			return applied;
		}

		private static TemplateDepthModule FindDepthModule( TemplateMultiPassMasterNode master )
		{
			TemplateDepthModule depth = null;
			if ( master.SubShaderModule.DepthOphelper.ValidZWrite || master.SubShaderModule.DepthOphelper.ValidZTest )
			{
				depth = master.SubShaderModule.DepthOphelper;
			}
			else if ( master.PassModule.DepthOphelper.ValidZWrite || master.PassModule.DepthOphelper.ValidZTest )
			{
				depth = master.PassModule.DepthOphelper;
			}
			return depth;
		}
	}
}
