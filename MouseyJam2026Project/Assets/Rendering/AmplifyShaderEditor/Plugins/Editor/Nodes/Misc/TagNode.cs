using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace AmplifyShaderEditor
{
	public enum TagNodeScope
	{
		SubShader,
		Pass
	}

	[Serializable]
	public sealed class TagNodeEntry
	{
		public string Name = string.Empty;
		public string Value = string.Empty;
		public TagNodeScope Scope = TagNodeScope.SubShader;
	}

	[Serializable]
	[NodeAttributes( "Tag", "Miscellaneous", "Adds SubShader or Pass tags to the generated shader whenever this node is generated", tags: "shader subshader pass tags" )]
	public sealed class TagNode : ParentNode
	{
		private const string NameStr = "Name";
		private const string NameTooltip = "Optional name shown below the node title.";
		private const string TagsStr = "Tags";
		private const string ValueStr = "Value";
		private const string ScopeStr = "Scope";
		private const string AutoRegisterStr = "Auto-Register";
		private const string AutoRegisterTooltip = "When off, the tags are only written while the node is connected to the Master Node; when on, they are always written, even with the node left unconnected.";
		private const string TitleFormatStr = "{0} = {1}";
		private const string EntryFormatStr = "Tag {0}";
		private const float ButtonLayoutWidth = 15;
		private const string InfoStr = "The tags are written whenever this node is generated. Nodes that pick one input at generation time (Switch by Pass, Switch by SRP Version, Function Switch, Debug Switch) can turn them off. Keyword and runtime switches (Switch, Toggle Switch, If, Compare) generate every input, so they cannot.\n\nWith Auto-Register on, the tags are always written and no switch can turn them off. Pass scope tags then go to every pass; wire the node into a pass instead to limit them to it.\n\nMaterial.GetTag only reads SubShader tags, so it cannot see a Pass scope tag.";

		[SerializeField]
		private List<TagNodeEntry> m_tags = new List<TagNodeEntry>() { new TagNodeEntry() };

		[SerializeField]
		private bool m_autoRegister = false;

		[SerializeField]
		private string m_name = string.Empty;

		private bool m_tagsFoldout = true;

		protected override void CommonInit( int uniqueId )
		{
			base.CommonInit( uniqueId );
			AddInputPort( WirePortDataType.FLOAT, false, Constants.EmptyPortValue );
			m_inputPorts[ 0 ].SetFreeForAll();
			AddOutputPort( WirePortDataType.FLOAT, Constants.EmptyPortValue );
			m_previewShaderGUID = "74e4d859fbdb2c0468de3612145f4929";
		}

		protected override void OnUniqueIDAssigned()
		{
			base.OnUniqueIDAssigned();
			// @diogo: outside graph so the master's auto-register pass reaches us from inside an SF subgraph too
			UIUtils.CurrentWindow.OutsideGraph.TagNodes.AddNode( this );
		}

		public override void OnInputPortConnected( int portId, int otherNodeId, int otherPortId, bool activateNode = true )
		{
			base.OnInputPortConnected( portId, otherNodeId, otherPortId, activateNode );
			m_inputPorts[ 0 ].MatchPortToConnection();
			m_outputPorts[ 0 ].ChangeType( m_inputPorts[ 0 ].DataType, m_inputPorts[ 0 ].StructName, false );
		}

		public override void OnConnectedOutputNodeChanges( int outputPortId, int otherNodeId, int otherPortId, string name, WirePortDataType type )
		{
			base.OnConnectedOutputNodeChanges( outputPortId, otherNodeId, otherPortId, name, type );
			m_inputPorts[ 0 ].MatchPortToConnection();
			m_outputPorts[ 0 ].ChangeType( m_inputPorts[ 0 ].DataType, m_inputPorts[ 0 ].StructName, false );
		}

		public override StructFieldMask FieldDemandForInput( int inputIndex, StructFieldMask received )
		{
			return ( inputIndex == 0 ) ? received : StructFieldMask.All;
		}

		private void UpdateTitle()
		{
			bool showTag = m_tags.Count == 1 && !string.IsNullOrEmpty( m_tags[ 0 ].Name );
			if ( !string.IsNullOrEmpty( m_name ) )
			{
				SetAdditonalTitleText( m_name );
			}
			else
			{
				SetAdditonalTitleText( showTag ? string.Format( TitleFormatStr, m_tags[ 0 ].Name, m_tags[ 0 ].Value ) : string.Empty );
			}
		}

		public override void DrawProperties()
		{
			base.DrawProperties();
			NodeUtils.DrawPropertyGroup( ref m_propertiesFoldout, Constants.ParameterLabelStr, DrawParameters );
			NodeUtils.DrawPropertyGroup( ref m_tagsFoldout, TagsStr, DrawTags, DrawTagsHeader );
			EditorGUILayout.HelpBox( InfoStr, MessageType.Info );
		}

		private void DrawParameters()
		{
			EditorGUI.BeginChangeCheck();
			m_name = EditorGUILayoutTextField( new GUIContent( NameStr, NameTooltip ), m_name );
			if ( EditorGUI.EndChangeCheck() )
			{
				// @diogo: semicolon is the save format field separator
				m_name = m_name.Replace( ';', ' ' );
				UpdateTitle();
			}

			m_autoRegister = EditorGUILayoutToggle( new GUIContent( AutoRegisterStr, AutoRegisterTooltip ), m_autoRegister );
		}

		private void DrawTagsHeader()
		{
			EditorGUILayout.Separator();
			if ( ListButton( UIUtils.PlusStyle, GUILayout.Width( Constants.PlusMinusButtonLayoutWidth ) ) )
			{
				m_tags.Add( new TagNodeEntry() );
				EditorGUI.FocusTextInControl( null );
				UpdateTitle();
			}

			if ( ListButton( UIUtils.MinusStyle, GUILayout.Width( Constants.PlusMinusButtonLayoutWidth ) ) && m_tags.Count > 1 )
			{
				m_tags.RemoveAt( m_tags.Count - 1 );
				EditorGUI.FocusTextInControl( null );
				UpdateTitle();
			}
		}

		private void DrawTags()
		{
			int markedToAdd = -1;
			int markedToDelete = -1;

			EditorGUI.BeginChangeCheck();
			for ( int i = 0; i < m_tags.Count; i++ )
			{
				TagNodeEntry tag = m_tags[ i ];
				EditorGUILayout.BeginHorizontal();
				EditorGUILayout.LabelField( string.Format( EntryFormatStr, i ) );
				if ( ListButton( UIUtils.PlusStyle, GUILayout.Width( ButtonLayoutWidth ) ) )
				{
					markedToAdd = i + 1;
				}

				if ( ListButton( UIUtils.MinusStyle, GUILayout.Width( ButtonLayoutWidth ) ) && m_tags.Count > 1 )
				{
					markedToDelete = i;
				}
				EditorGUILayout.EndHorizontal();

				EditorGUI.indentLevel += 1;
				tag.Name = EditorGUILayoutTextField( NameStr, tag.Name );
				tag.Value = EditorGUILayoutTextField( ValueStr, tag.Value );
				tag.Scope = ( TagNodeScope )EditorGUILayoutEnumPopup( ScopeStr, tag.Scope );
				EditorGUI.indentLevel -= 1;
			}

			if ( markedToAdd > -1 )
			{
				m_tags.Insert( markedToAdd, new TagNodeEntry() );
				EditorGUI.FocusTextInControl( null );
			}

			if ( markedToDelete > -1 )
			{
				m_tags.RemoveAt( markedToDelete );
				EditorGUI.FocusTextInControl( null );
			}

			if ( EditorGUI.EndChangeCheck() )
			{
				for ( int i = 0; i < m_tags.Count; i++ )
				{
					// @diogo: semicolon is the save format field separator
					m_tags[ i ].Name = UIUtils.RemoveShaderInvalidCharacters( m_tags[ i ].Name ).Replace( ';', ' ' );
					m_tags[ i ].Value = UIUtils.RemoveShaderInvalidCharacters( m_tags[ i ].Value ).Replace( ';', ' ' );
				}
				UpdateTitle();
			}
		}

		public override string GenerateShaderForOutput( int outputId, ref MasterNodeDataCollector dataCollector, bool ignoreLocalvar )
		{
			base.GenerateShaderForOutput( outputId, ref dataCollector, ignoreLocalvar );
			ContributeTags( ref dataCollector );

			// @diogo: an unconnected OBJECT port has no value to generate
			if ( !m_inputPorts[ 0 ].IsConnected && m_inputPorts[ 0 ].DataType == WirePortDataType.OBJECT )
			{
				return "0";
			}

			return m_inputPorts[ 0 ].GenerateShaderForOutput( ref dataCollector, m_inputPorts[ 0 ].DataType, ignoreLocalvar );
		}

		// @diogo: wired nodes too, so Pass scope tags reach passes the wire doesn't; AddToTags dedupes by name
		public void CheckIfAutoRegister( ref MasterNodeDataCollector dataCollector )
		{
			if ( m_autoRegister )
			{
				ContributeTags( ref dataCollector );
			}
		}

		private void ContributeTags( ref MasterNodeDataCollector dataCollector )
		{
			for ( int i = 0; i < m_tags.Count; i++ )
			{
				dataCollector.AddToTags( UniqueId, m_tags[ i ].Name, m_tags[ i ].Value, m_tags[ i ].Scope == TagNodeScope.SubShader );
			}
		}

		public override void ReadFromString( ref string[] nodeParams )
		{
			base.ReadFromString( ref nodeParams );
			int count = Convert.ToInt32( GetCurrentParam( ref nodeParams ) );
			m_tags.Clear();
			for ( int i = 0; i < count; i++ )
			{
				TagNodeEntry tag = new TagNodeEntry();
				tag.Name = GetCurrentParam( ref nodeParams );
				tag.Value = GetCurrentParam( ref nodeParams );
				tag.Scope = ( TagNodeScope )Enum.Parse( typeof( TagNodeScope ), GetCurrentParam( ref nodeParams ) );
				m_tags.Add( tag );
			}
			m_autoRegister = Convert.ToBoolean( GetCurrentParam( ref nodeParams ) );
			m_name = GetCurrentParam( ref nodeParams );
			UpdateTitle();
		}

		public override void WriteToString( ref string nodeInfo, ref string connectionsInfo )
		{
			base.WriteToString( ref nodeInfo, ref connectionsInfo );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_tags.Count );
			for ( int i = 0; i < m_tags.Count; i++ )
			{
				IOUtils.AddFieldValueToString( ref nodeInfo, m_tags[ i ].Name );
				IOUtils.AddFieldValueToString( ref nodeInfo, m_tags[ i ].Value );
				IOUtils.AddFieldValueToString( ref nodeInfo, m_tags[ i ].Scope );
			}
			IOUtils.AddFieldValueToString( ref nodeInfo, m_autoRegister );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_name );
		}

		public override void Destroy()
		{
			base.Destroy();
			UIUtils.CurrentWindow.OutsideGraph.TagNodes.RemoveNode( this );
		}

		public bool AutoRegister { get { return m_autoRegister; } }
	}
}
