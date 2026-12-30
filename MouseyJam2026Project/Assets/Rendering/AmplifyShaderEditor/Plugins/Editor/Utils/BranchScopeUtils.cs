// Amplify Shader Editor - Visual Shader Editing Tool
// Copyright (c) Amplify Creations, Lda <info@amplify.pt>

using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;

namespace AmplifyShaderEditor
{
	public class BranchArmAnalysis
	{
		// @diogo: final verdict: generate this arm inside braces
		public bool Scoped;
		// @diogo: nodes (+ output port unique id) to pre-generate before the conditional
		public List<BranchFrontierEntry> Frontier = new List<BranchFrontierEntry>();
		// @diogo: derivative-dependent code found in the would-be-scoped set
		public bool Hazard;
		// @diogo: outputs also read by arms of other switches under the same condition; generated once, above the
		// conditional, inside a braced SharedGuard that exports each one to a local declared outside it
		public List<BranchFrontierEntry> Shared = new List<BranchFrontierEntry>();
		public string SharedGuard;
		public bool SharedUniform;
		// @diogo: the arm taken exactly when this one is not, set by PairArms; their shared guards merge into one if/else
		public BranchArmAnalysis Opposite;
		public bool IsElse;
		public bool SharedPending;
	}

	public struct BranchFrontierEntry
	{
		public ParentNode Node;
		public int OutputPortId;
		// Function Node whose outside graph holds Node, or null when Node lives in the branch node's own graph
		public FunctionNode Portal;
	}

	[NoAutoStaticsCleanup]
	public static class BranchScopeUtils
	{
		// @diogo: exact-string-with-paren matching keeps the explicit-LOD/grad variants from tripping
		private static readonly string[] s_derivativeCalls =
		{
			"ddx",
			"ddy",
			"fwidth",
			"tex2D(",
			"tex2Dproj(",
			"tex2Dbias(",
			"tex3D(",
			"tex3Dbias(",
			"texCUBE(",
			"texCUBEbias(",
			"tex2DArray(",
			"SAMPLE_TEXTURE2D(",
			"SAMPLE_TEXTURE2D_X(",
			"SAMPLE_TEXTURE2D_BIAS(",
			"SAMPLE_TEXTURE3D(",
			"SAMPLE_TEXTURE3D_BIAS(",
			"SAMPLE_TEXTURECUBE(",
			"SAMPLE_TEXTURECUBE_BIAS(",
			"SAMPLE_TEXTURE2D_ARRAY(",
			"SAMPLE_TEXTURE2D_ARRAY_BIAS(",
			"SAMPLE_DEPTH_TEXTURE(",
			"UNITY_SAMPLE_TEX2D(",
			"UNITY_SAMPLE_TEX2D_SAMPLER(",
			"UNITY_SAMPLE_TEX3D(",
			"UNITY_SAMPLE_TEXCUBE(",
			"UNITY_SAMPLE_TEX2DARRAY(",
			"UNITY_SAMPLE_TEX2DARRAY_BIAS(",
			"UNITY_SAMPLE_SCREENSPACE_TEXTURE(",
			".Sample(",
			".SampleBias("
		};

		// @diogo: families whose value is either a draw call constant or a pure function of their own input
		// ports; a category left out only costs an optimization, so anything unlisted counts as varying (#365)
		private static readonly HashSet<string> s_uniformCategories = new HashSet<string>
		{
			"Constants And Properties",
			"Logical Operators",
			"Math Operators",
			"Matrix Operators",
			"Matrix Transform",
			"Object",
			"Object Transform",
			"Time",
			"Trigonometry Operators",
			"Vector Operators"
		};

		public static bool Enabled { get { return Preferences.User.OptimizedBranching; } }

		public static BranchArmAnalysis AnalyzeArm( ParentNode branchNode, InputPort armPort, ref MasterNodeDataCollector dataCollector, bool divergentFlow = true, string armGuard = null )
		{
			BranchArmAnalysis analysis = new BranchArmAnalysis();

			// @diogo: the preference gates the optimization only - a preprocessor branch is scoped for
			// correctness and must not be revertible by a switch meant for bisecting runtime branches (#674)

			// @diogo: linked ports indirect into another master node's port, out of this graph's reach
			if ( ( divergentFlow && !Enabled ) || !armPort.IsConnected || armPort.ExternalLink != null )
			{
				return analysis;
			}

			// @diogo: a divergent condition cannot take derivative work that used to run above it (#365)
			bool uniformCondition = !divergentFlow || ConditionIsUniform( branchNode );
			string armKey = ( armGuard != null ) ? ArmKey( branchNode, armPort.PortId, dataCollector ) : null;
			HashSet<ParentNode> exclusive = AnalyzeScope( branchNode, armPort, dataCollector, null, new Dictionary<ParentGraph, HashSet<ParentNode>>(), analysis.Frontier, armKey, analysis.Shared, uniformCondition || !dataCollector.IsFragmentCategory );
			if ( exclusive.Count == 0 )
			{
				return analysis;
			}

			// @diogo: a uniform condition keeps the whole quad on one path, so implicit derivatives stay
			// defined inside the branch (#365)

			// @diogo: a preprocessor branch is resolved before compilation, so nothing inside it ever sits
			// in divergent flow and no hazard can apply (#674)
			analysis.Hazard = divergentFlow && dataCollector.IsFragmentCategory &&
				ContainsHazard( exclusive ) && !ConditionIsUniform( branchNode );
			analysis.Scoped = !analysis.Hazard;
			if ( analysis.Shared.Count > 0 )
			{
				analysis.SharedGuard = armGuard;
				analysis.SharedUniform = uniformCondition;
			}
			return analysis;
		}

		// @diogo: Switch branches on a keyword and Toggle on its own material property, so both are uniform
		// whatever feeds their arms; the remaining ones are only uniform if their condition is (#365)
		public static bool ConditionIsUniform( ParentNode branchNode )
		{
			bool result = false;
			if ( branchNode is StaticSwitch || branchNode is ToggleSwitchNode )
			{
				result = true;
			}
			else if ( branchNode is Compare || branchNode is ConditionalIfNode )
			{
				result = ConditionPortIsUniform( branchNode.InputPorts[ 0 ] ) && ConditionPortIsUniform( branchNode.InputPorts[ 1 ] );
			}
			else if ( branchNode is SwitchByIndexNode )
			{
				// @diogo: port 0 is the index, everything past it is an arm
				result = ConditionPortIsUniform( branchNode.InputPorts[ 0 ] );
			}
			return result;
		}

		private static bool ConditionPortIsUniform( InputPort port )
		{
			bool result = false;
			// @diogo: a linked port indirects into another master node's port, out of this graph's reach
			if ( port.ExternalLink == null )
			{
				// @diogo: an unconnected port holds an inline constant
				result = !port.IsConnected || UpstreamIsUniform( port.GetOutputNode(), new HashSet<ParentNode>() );
			}
			return result;
		}

		private static bool UpstreamIsUniform( ParentNode node, HashSet<ParentNode> visited )
		{
			bool result = false;
			if ( node != null )
			{
				if ( !visited.Add( node ) )
				{
					// @diogo: the walk unwinds on the first rejection, so a node reached twice was accepted
					result = true;
				}
				else if ( IsUniformNode( node ) )
				{
					result = true;
					if ( node is GetLocalVarNode getLocalVarNode )
					{
						RegisterLocalVarNode source = getLocalVarNode.CurrentSelected;
						result = source != null && UpstreamIsUniform( source, visited );
					}
					else
					{
						List<InputPort> inputPorts = node.InputPorts;
						for ( int p = 0; p < inputPorts.Count && result; p++ )
						{
							if ( inputPorts[ p ].IsConnected )
							{
								result = UpstreamIsUniform( inputPorts[ p ].GetOutputNode(), visited );
							}
						}
					}
				}
			}
			return result;
		}

		private static bool IsUniformNode( ParentNode node )
		{
			bool result = false;
			// @diogo: these read a screen space derivative or the interpolated tangent frame despite sitting
			// in an otherwise uniform category
			if ( !( node is DdxOpNode || node is DdyOpNode || node is FWidthOpNode || node is WorldToTangentMatrix ||
				node is TransformPositionNode || node is TransformDirectionNode || node is TransformVectorOpNode ) )
			{
				// @diogo: relays and local vars are Miscellaneous, they only forward what feeds them
				result = node is RelayNode || node is WireNode || node is RegisterLocalVarNode || node is GetLocalVarNode ||
					( node.Attributes != null && s_uniformCategories.Contains( node.Attributes.Category ) );
			}
			return result;
		}

		public static void PreGenerateFrontier( BranchArmAnalysis arm, ref MasterNodeDataCollector dataCollector )
		{
			// @diogo: a frontier node that inlines emits no line to hoist and would regenerate inside the braces (#365)
			dataCollector.PushHazardDeclarations();

			for ( int i = 0; i < arm.Frontier.Count; i++ )
			{
				PreGenerateEntry( arm.Frontier[ i ], ref dataCollector );
			}

			dataCollector.PopHazardDeclarations();

			if ( arm.Shared.Count > 0 )
			{
				BranchArmAnalysis opposite = arm.Opposite;
				if ( opposite == null || !opposite.Scoped || opposite.Shared.Count == 0 )
				{
					PreGenerateShared( arm, null, ref dataCollector );
				}
				else if ( opposite.SharedPending )
				{
					PreGenerateShared( arm.IsElse ? opposite : arm, arm.IsElse ? arm : opposite, ref dataCollector );
				}
				else
				{
					// @diogo: waits for the opposite arm's frontier, which has to land above the merged conditional too
					arm.SharedPending = true;
				}
			}
		}

		// @diogo: elseArm must be taken exactly when ifArm is not; a node calls this before pre-generating either
		public static void PairArms( BranchArmAnalysis ifArm, BranchArmAnalysis elseArm )
		{
			ifArm.Opposite = elseArm;
			elseArm.Opposite = ifArm;
			elseArm.IsElse = true;
		}

		// @diogo: braced like any arm, so whatever the shared nodes declare on the way stays out of the enclosing
		// scope; the exported locals are declared in every variant, so a read can never hit an undeclared name
		private static void PreGenerateShared( BranchArmAnalysis arm, BranchArmAnalysis elseArm, ref MasterNodeDataCollector dataCollector )
		{
			int nodeId = arm.Shared[ 0 ].Node.UniqueId;
			bool preprocessor = arm.SharedGuard.StartsWith( "#if " );
			string[] exports = DeclareShared( arm, nodeId, ref dataCollector );
			string[] elseExports = ( elseArm != null ) ? DeclareShared( elseArm, nodeId, ref dataCollector ) : null;

			dataCollector.AddLocalVariable( nodeId, arm.SharedGuard, true );
			GenerateSharedBlock( arm, exports, nodeId, preprocessor, ref dataCollector );
			if ( elseArm != null )
			{
				dataCollector.AddLocalVariable( nodeId, preprocessor ? "#else" : "else", true );
				GenerateSharedBlock( elseArm, elseExports, nodeId, preprocessor, ref dataCollector );
			}
			if ( preprocessor )
			{
				dataCollector.AddLocalVariable( nodeId, "#endif", true );
			}

			PublishShared( arm, exports, dataCollector.PortCategory );
			if ( elseArm != null )
			{
				PublishShared( elseArm, elseExports, dataCollector.PortCategory );
			}
		}

		private static string[] DeclareShared( BranchArmAnalysis arm, int nodeId, ref MasterNodeDataCollector dataCollector )
		{
			string[] exports = new string[ arm.Shared.Count ];
			for ( int i = 0; i < arm.Shared.Count; i++ )
			{
				ParentNode node = arm.Shared[ i ].Node;
				OutputPort outputPort = node.GetOutputPortByUniqueId( arm.Shared[ i ].OutputPortId );
				string type = UIUtils.PrecisionWirePortToCgType( node.CurrentPrecisionType, outputPort.DataType );
				exports[ i ] = "branchShared" + node.OutputId + "_" + outputPort.PortId;
				dataCollector.AddLocalVariable( nodeId, type + " " + exports[ i ] + " = ( " + type + " )0;", true );
			}
			return exports;
		}

		private static void GenerateSharedBlock( BranchArmAnalysis arm, string[] exports, int nodeId, bool preprocessor, ref MasterNodeDataCollector dataCollector )
		{
			dataCollector.AddLocalVariable( nodeId, "{", true );
			dataCollector.PushBranchScope( arm.SharedUniform, preprocessor ? arm.SharedGuard.Substring( 4 ) : null );
			for ( int i = 0; i < arm.Shared.Count; i++ )
			{
				ParentNode node = arm.Shared[ i ].Node;
				OutputPort outputPort = node.GetOutputPortByUniqueId( arm.Shared[ i ].OutputPortId );
				string value = outputPort.IsLocalValue( dataCollector.PortCategory ) ? outputPort.LocalValue( dataCollector.PortCategory ) : node.GenerateShaderForOutput( outputPort.PortId, ref dataCollector, false );
				dataCollector.AddLocalVariable( nodeId, exports[ i ] + " = " + value + ";", true );
			}
			dataCollector.PopBranchScope();
			dataCollector.AddLocalVariable( nodeId, "}", true );
		}

		private static void PublishShared( BranchArmAnalysis arm, string[] exports, MasterNodePortCategory category )
		{
			for ( int i = 0; i < arm.Shared.Count; i++ )
			{
				arm.Shared[ i ].Node.GetOutputPortByUniqueId( arm.Shared[ i ].OutputPortId ).SetLocalValue( exports[ i ], category );
			}
		}

		private static void PreGenerateEntry( BranchFrontierEntry entry, ref MasterNodeDataCollector dataCollector )
		{
			ParentGraph cachedGraph = null;
			if ( entry.Portal != null )
			{
				cachedGraph = entry.Portal.ContainerGraph.ParentWindow.CustomGraph;
				entry.Portal.ContainerGraph.ParentWindow.CustomGraph = entry.Portal.OutsideGraph;
			}

			OutputPort outputPort = entry.Node.GetOutputPortByUniqueId( entry.OutputPortId );
			if ( outputPort == null || !outputPort.IsLocalValue( dataCollector.PortCategory ) )
			{
				entry.Node.GenerateShaderForOutput( entry.OutputPortId, ref dataCollector, false );
			}

			if ( entry.Portal != null )
			{
				entry.Portal.ContainerGraph.ParentWindow.CustomGraph = cachedGraph;
			}
		}

		// @diogo: braces every arm of a preprocessor conditional, scoped or not: without them a line emitted
		// inside one arm leaks into the enclosing scope of the variant that takes it, and a re-emission
		// outside the branch then redeclares it. Callers hoist the assigned local above the conditional (#674)

		// @diogo: condition must hold whenever the arm is taken, "!" prefix for a negation; null claims
		// nothing, which is always safe (#443)
		public static void EmitBracedArm( int nodeId, BranchArmAnalysis arm, InputPort armPort, string varName, string armCode, string condition, ref MasterNodeDataCollector dataCollector )
		{
			string value = armCode;
			dataCollector.AddLocalVariable( nodeId, "{", true );
			if ( arm.Scoped )
			{
				dataCollector.PushBranchScope( uniformCondition: true, condition );
				value = armPort.GeneratePortInstructions( ref dataCollector );
			}
			// @diogo: an open scope already indents everything it emits, so the literal tab is only
			// needed for the arms that stay flat
			dataCollector.AddLocalVariable( nodeId, ( arm.Scoped ? string.Empty : "\t" ) + varName + " = " + value + ";", true );
			if ( arm.Scoped )
			{
				dataCollector.PopBranchScope();
			}
			dataCollector.AddLocalVariable( nodeId, "}", true );
		}

		// @diogo: flat pre-generation of a hazard-refused arm, so its derivative work lands above the conditional (#365)
		public static string PreGenerateFallback( BranchArmAnalysis arm, InputPort armPort, ref MasterNodeDataCollector dataCollector )
		{
			BeginFallback( arm, ref dataCollector );
			string result = armPort.GeneratePortInstructions( ref dataCollector );
			EndFallback( arm, ref dataCollector );
			return result;
		}

		public static string PreGenerateFallback( BranchArmAnalysis arm, InputPort armPort, ref MasterNodeDataCollector dataCollector, WirePortDataType inputPortType, bool ignoreLocalVar, bool autoCast )
		{
			BeginFallback( arm, ref dataCollector );
			string result = armPort.GenerateShaderForOutput( ref dataCollector, inputPortType, ignoreLocalVar, autoCast );
			EndFallback( arm, ref dataCollector );
			return result;
		}

		private static void BeginFallback( BranchArmAnalysis arm, ref MasterNodeDataCollector dataCollector )
		{
			if ( arm.Hazard )
			{
				dataCollector.PushHazardDeclarations();
			}
		}

		private static void EndFallback( BranchArmAnalysis arm, ref MasterNodeDataCollector dataCollector )
		{
			if ( arm.Hazard )
			{
				dataCollector.PopHazardDeclarations();
			}
		}

		// @diogo: closure, exclusivity and frontier of one arm port in the graph that is current, then the
		// crossing into the parent graph; one pipeline for the arm itself and every Function Input it crosses
		private static HashSet<ParentNode> AnalyzeScope( ParentNode branchNode, InputPort armPort, MasterNodeDataCollector dataCollector, FunctionNode portal, Dictionary<ParentGraph, HashSet<ParentNode>> referenceSources, List<BranchFrontierEntry> frontier, string siblingKey = null, List<BranchFrontierEntry> shared = null, bool sharedHazardAllowed = false )
		{
			HashSet<ParentNode> exclusive = new HashSet<ParentNode>();
			ParentNode entryNode = armPort.GetOutputNode();
			if ( entryNode != null )
			{
				int entryPortId = armPort.ExternalReferences[ 0 ].PortId;
				List<ParentNode> closure = BuildClosure( entryNode, entryPortId, dataCollector );
				if ( closure.Count > 0 )
				{
					exclusive = BuildExclusiveSet( closure, branchNode, armPort, referenceSources, dataCollector, null );
					if ( siblingKey != null )
					{
						// @diogo: a node read by same-condition arms of other switches is exclusive to the condition,
						// not to this arm; left out, it runs whatever the condition
						HashSet<ParentNode> conditionExclusive = BuildExclusiveSet( closure, branchNode, armPort, referenceSources, dataCollector, siblingKey );
						if ( conditionExclusive.Count > exclusive.Count && ( sharedHazardAllowed || !SharedContainsHazard( conditionExclusive, exclusive ) ) &&
							CollectShared( closure, exclusive, conditionExclusive, branchNode, armPort, siblingKey, shared, dataCollector ) )
						{
							exclusive = conditionExclusive;
						}
					}
					if ( exclusive.Count > 0 )
					{
						CollectFrontier( branchNode.ContainerGraph, closure, exclusive, entryNode, entryPortId, portal, frontier, dataCollector );
						CrossFunctionInputs( closure, exclusive, dataCollector, referenceSources, frontier );
					}
				}
			}
			return exclusive;
		}

		// @diogo: upstream closure of the arm, in discovery order; sets are keyed by node object since
		// unique ids collide across shader function graphs
		private static List<ParentNode> BuildClosure( ParentNode entryNode, int entryPortId, MasterNodeDataCollector dataCollector )
		{
			List<ParentNode> closure = new List<ParentNode>();
			HashSet<ParentNode> visited = new HashSet<ParentNode>();

			TryCollect( entryNode, entryPortId, dataCollector, closure, visited );

			for ( int i = 0; i < closure.Count; i++ )
			{
				ParentNode node = closure[ i ];
				if ( node is GetLocalVarNode getLocalVarNode )
				{
					RegisterLocalVarNode source = getLocalVarNode.CurrentSelected;
					if ( source != null )
					{
						TryCollect( source, source.OutputPorts[ 0 ].PortId, dataCollector, closure, visited );
					}
				}
				else if ( GetCrossingInput( node ) == null )
				{
					// @diogo: a function node is an atomic unit here, only its outer ports are walked
					List<InputPort> inputPorts = node.InputPorts;
					for ( int p = 0; p < inputPorts.Count; p++ )
					{
						if ( inputPorts[ p ].IsConnected && !IsDeadEdge( node, inputPorts[ p ].PortId, dataCollector ) && !IsVertexSideInput( node, inputPorts[ p ].PortId, dataCollector ) )
						{
							TryCollect( inputPorts[ p ].GetOutputNode(), inputPorts[ p ].ExternalReferences[ 0 ].PortId, dataCollector, closure, visited );
						}
					}
				}
			}
			return closure;
		}

		private static void TryCollect( ParentNode node, int outputPortId, MasterNodeDataCollector dataCollector, List<ParentNode> closure, HashSet<ParentNode> visited )
		{
			if ( node != null )
			{
				OutputPort outputPort = node.GetOutputPortByUniqueId( outputPortId );
				// @diogo: already emitted at a visible location, so neither it nor its upstream belong to the arm
				if ( outputPort == null || !outputPort.IsLocalValue( dataCollector.PortCategory ) )
				{
					if ( visited.Add( node ) )
					{
						closure.Add( node );
					}
				}
			}
		}

		private static HashSet<ParentNode> BuildExclusiveSet( List<ParentNode> closure, ParentNode branchNode, InputPort armPort, Dictionary<ParentGraph, HashSet<ParentNode>> referenceSourcesByGraph, MasterNodeDataCollector dataCollector, string siblingKey )
		{
			HashSet<ParentNode> exclusive = new HashSet<ParentNode>( closure );
			Dictionary<ParentNode, bool> liveness = new Dictionary<ParentNode, bool>();

			// @diogo: one whole-graph scan per graph per arm, however many Function Inputs cross into it
			ParentGraph graph = branchNode.ContainerGraph;
			if ( !referenceSourcesByGraph.TryGetValue( graph, out HashSet<ParentNode> referenceSources ) )
			{
				referenceSources = CollectReferenceSources( graph );
				referenceSourcesByGraph.Add( graph, referenceSources );
			}

			bool changed = true;
			while ( changed )
			{
				changed = false;
				for ( int i = 0; i < closure.Count; i++ )
				{
					ParentNode node = closure[ i ];
					if ( exclusive.Contains( node ) && !StaysExclusive( node, exclusive, referenceSources, branchNode, armPort, liveness, dataCollector, siblingKey ) )
					{
						exclusive.Remove( node );
						changed = true;
					}
				}
			}
			return exclusive;
		}

		private static bool StaysExclusive( ParentNode node, HashSet<ParentNode> exclusive, HashSet<ParentNode> referenceSources, ParentNode branchNode, InputPort armPort, Dictionary<ParentNode, bool> liveness, MasterNodeDataCollector dataCollector, string siblingKey )
		{
			bool result = true;

			if ( GetSwitchReference( node ) != null || referenceSources.Contains( node ) || SpansBothStages( node ) )
			{
				result = false;
			}
			else
			{
				// @diogo: wire ids index the graph the branch node lives in, not the window's ambient one
				ParentGraph graph = branchNode.ContainerGraph;
				List<OutputPort> outputPorts = node.OutputPorts;
				for ( int p = 0; p < outputPorts.Count && result; p++ )
				{
					List<WireReference> connections = outputPorts[ p ].ExternalReferences;
					for ( int c = 0; c < connections.Count && result; c++ )
					{
						result = !ConsumerEscapes( graph.GetNode( connections[ c ].NodeId ), connections[ c ].PortId, exclusive, branchNode, armPort, liveness, dataCollector, siblingKey );
					}
				}

				// @diogo: the Register -> Get link is not a wire, its readers are consumers all the same
				if ( result && node is RegisterLocalVarNode registerLocalVarNode )
				{
					List<GetLocalVarNode> readers = registerLocalVarNode.NodeReferences;
					for ( int r = 0; r < readers.Count && result; r++ )
					{
						result = !ConsumerEscapes( readers[ r ], -1, exclusive, branchNode, armPort, liveness, dataCollector, siblingKey );
					}
				}
			}

			return result;
		}

		private static bool ConsumerEscapes( ParentNode consumer, int consumerPortId, HashSet<ParentNode> exclusive, ParentNode branchNode, InputPort armPort, Dictionary<ParentNode, bool> liveness, MasterNodeDataCollector dataCollector, string siblingKey )
		{
			bool result = false;
			// @diogo: the arm's own entry edge is the one consumer that lives inside the scope
			if ( consumer != null && !( consumer == branchNode && consumerPortId == armPort.PortId ) )
			{
				if ( consumer is OutputNode )
				{
					result = OutputPortIsLive( consumer, consumerPortId );
				}
				else if ( ReachesLiveCode( consumer, consumerPortId, branchNode.ContainerGraph, liveness, dataCollector ) )
				{
					result = !exclusive.Contains( consumer ) && !IsSiblingArm( consumer, consumerPortId, siblingKey, dataCollector );
				}
			}
			return result;
		}

		// @diogo: only a direct edge qualifies: the sibling then reads the exported local and generates nothing
		// of its own for the shared node
		private static bool IsSiblingArm( ParentNode consumer, int consumerPortId, string siblingKey, MasterNodeDataCollector dataCollector )
		{
			return siblingKey != null && ArmKey( consumer, consumerPortId, dataCollector ) == siblingKey;
		}

		// Identity of the condition an arm is taken under, equal for two arms only when they are always taken together;
		// null when the arm has none that can be told. A guard written from constants alone is its own key, one that
		// reads generated operands is keyed by what feeds them instead
		private static string ArmKey( ParentNode node, int portId, MasterNodeDataCollector dataCollector )
		{
			string key = null;
			if ( node is StaticSwitch staticSwitch )
			{
				key = staticSwitch.ArmGuard( portId, dataCollector );
			}
			else if ( node is ToggleSwitchNode toggleSwitchNode )
			{
				key = toggleSwitchNode.ArmGuard( portId );
			}
			else if ( node is MaterialQualityNode materialQualityNode )
			{
				key = materialQualityNode.ArmGuard( portId );
			}
			else if ( node is SwitchByUnityVersionNode switchByUnityVersionNode )
			{
				key = switchByUnityVersionNode.ArmGuard( portId );
			}
			else if ( node is Compare compare )
			{
				key = compare.ArmKey( portId );
			}
			else if ( node is ConditionalIfNode conditionalIfNode )
			{
				key = conditionalIfNode.ArmKey( portId );
			}
			else if ( node is SwitchByIndexNode switchByIndexNode )
			{
				key = switchByIndexNode.ArmKey( portId );
			}
			return key;
		}

		// Identity of what feeds a condition port, standing in for its generated value when two conditions are compared;
		// null when it cannot be told
		public static string ConditionSourceKey( InputPort port )
		{
			string key = null;
			// @diogo: a linked port indirects into another master node's port, out of this graph's reach
			if ( port.ExternalLink == null )
			{
				if ( port.IsConnected )
				{
					WireReference source = port.ExternalReferences[ 0 ];
					key = "<" + source.NodeId + ":" + source.PortId + ":" + port.DataType + ">";
				}
				else
				{
					key = "<" + port.DataType + ":" + port.InternalData + ">";
				}
			}
			return key;
		}

		private static bool SharedContainsHazard( HashSet<ParentNode> conditionExclusive, HashSet<ParentNode> armExclusive )
		{
			List<ParentNode> sharedNodes = new List<ParentNode>();
			foreach ( ParentNode node in conditionExclusive )
			{
				if ( !armExclusive.Contains( node ) )
				{
					sharedNodes.Add( node );
				}
			}
			return ContainsHazard( sharedNodes );
		}

		// @diogo: every output read from outside the shared set - by this arm or by a sibling - needs an export,
		// since the guard's braces hide the rest; false when one of them has no type a plain local can carry
		private static bool CollectShared( List<ParentNode> closure, HashSet<ParentNode> armExclusive, HashSet<ParentNode> conditionExclusive, ParentNode branchNode, InputPort armPort, string siblingKey, List<BranchFrontierEntry> shared, MasterNodeDataCollector dataCollector )
		{
			bool result = true;
			ParentGraph graph = branchNode.ContainerGraph;
			for ( int i = 0; i < closure.Count && result; i++ )
			{
				ParentNode node = closure[ i ];
				if ( conditionExclusive.Contains( node ) && !armExclusive.Contains( node ) )
				{
					List<OutputPort> outputPorts = node.OutputPorts;
					for ( int p = 0; p < outputPorts.Count && result; p++ )
					{
						bool exported = p == 0 && node is RegisterLocalVarNode registerLocalVarNode && HasExclusiveReader( registerLocalVarNode, armExclusive );
						List<WireReference> connections = outputPorts[ p ].ExternalReferences;
						for ( int c = 0; c < connections.Count && !exported; c++ )
						{
							ParentNode consumer = graph.GetNode( connections[ c ].NodeId );
							int consumerPortId = connections[ c ].PortId;
							exported = consumer != null && !IsDeadEdge( consumer, consumerPortId, dataCollector ) &&
								( armExclusive.Contains( consumer ) || ( consumer == branchNode && consumerPortId == armPort.PortId ) || IsSiblingArm( consumer, consumerPortId, siblingKey, dataCollector ) );
						}

						if ( exported )
						{
							result = IsExportable( outputPorts[ p ].DataType );
							AddFrontier( shared, node, outputPorts[ p ].PortId, null );
						}
					}
				}
			}

			if ( !result )
			{
				shared.Clear();
			}
			return result;
		}

		private static bool IsExportable( WirePortDataType dataType )
		{
			return dataType == WirePortDataType.FLOAT || dataType == WirePortDataType.FLOAT2 || dataType == WirePortDataType.FLOAT3 ||
				dataType == WirePortDataType.FLOAT4 || dataType == WirePortDataType.COLOR || dataType == WirePortDataType.INT ||
				dataType == WirePortDataType.FLOAT3x3 || dataType == WirePortDataType.FLOAT4x4;
		}

		// @diogo: master ports and shader function outputs are outside by definition, and never carry
		// category bits; a locked one keeps its wire but contributes nothing to this compile
		private static bool OutputPortIsLive( ParentNode outputNode, int portId )
		{
			InputPort port = outputNode.GetInputPortByUniqueId( portId );
			return port == null || port.IsConnected;
		}

		// @diogo: a consumer the pre-pass never categorized still counts as live when its downstream reaches
		// categorized code or a connected output, and as dead only when every path dangles
		private static bool ReachesLiveCode( ParentNode node, int portId, ParentGraph graph, Dictionary<ParentNode, bool> liveness, MasterNodeDataCollector dataCollector )
		{
			bool result;
			if ( node is OutputNode )
			{
				result = OutputPortIsLive( node, portId );
			}
			else if ( IsDeadEdge( node, portId, dataCollector ) )
			{
				result = false;
			}
			else if ( node.Category != 0 )
			{
				result = true;
			}
			else if ( !liveness.TryGetValue( node, out result ) )
			{
				// @diogo: seeded dead so a cycle back into this node reads as nothing new until the walk completes
				liveness.Add( node, false );

				List<OutputPort> outputPorts = node.OutputPorts;
				for ( int p = 0; p < outputPorts.Count && !result; p++ )
				{
					List<WireReference> connections = outputPorts[ p ].ExternalReferences;
					for ( int c = 0; c < connections.Count && !result; c++ )
					{
						ParentNode consumer = graph.GetNode( connections[ c ].NodeId );
						result = consumer != null && ReachesLiveCode( consumer, connections[ c ].PortId, graph, liveness, dataCollector );
					}
				}

				if ( !result && node is RegisterLocalVarNode registerLocalVarNode )
				{
					List<GetLocalVarNode> readers = registerLocalVarNode.NodeReferences;
					for ( int r = 0; r < readers.Count && !result; r++ )
					{
						result = readers[ r ] != null && ReachesLiveCode( readers[ r ], -1, graph, liveness, dataCollector );
					}
				}

				liveness[ node ] = result;
			}
			return result;
		}

		// @diogo: a wire into an input that will not generate in this pass: a Function Switch option that is not
		// selected, or a Struct node field the pre-pass did not ask for
		private static bool IsDeadEdge( ParentNode consumer, int portId, MasterNodeDataCollector dataCollector )
		{
			return IsUnselectedOption( consumer, portId ) || ( consumer is StructNode structNode && !structNode.IsInputLive( portId, dataCollector ) );
		}

		// @diogo: a fragment node that generates this input vertex-side (GenerateInputInVertex) takes it out of the
		// arm's code; walked, a chain also used elsewhere would be pre-generated in fragment above the branch (#443)
		private static bool IsVertexSideInput( ParentNode node, int portId, MasterNodeDataCollector dataCollector )
		{
			bool result = false;
			if ( dataCollector.IsFragmentCategory )
			{
				if ( node is VertexToFragmentNode )
				{
					result = portId == 0;
				}
				else if ( node is DepthFade )
				{
					result = portId == 1 && ( dataCollector.IsTemplate || !dataCollector.TesselationActive );
				}
				else if ( node is CameraDepthFade )
				{
					result = portId == 2;
				}
				else if ( node is SurfaceDepthNode )
				{
					result = portId == 0 && dataCollector.IsTemplate;
				}
			}
			return result;
		}

		// @diogo: a Function Switch only ever generates its selected option, so a wire into any other input is dead
		private static bool IsUnselectedOption( ParentNode consumer, int portId )
		{
			return consumer is FunctionSwitch functionSwitch && consumer.GetInputPortByUniqueId( portId ) != consumer.InputPorts[ functionSwitch.GetCurrentSelectedInput() ];
		}

		private static void CollectFrontier( ParentGraph graph, List<ParentNode> closure, HashSet<ParentNode> exclusive, ParentNode entryNode, int entryPortId, FunctionNode portal, List<BranchFrontierEntry> frontier, MasterNodeDataCollector dataCollector )
		{
			for ( int i = 0; i < closure.Count; i++ )
			{
				ParentNode node = closure[ i ];
				if ( !exclusive.Contains( node ) )
				{
					if ( node == entryNode )
					{
						AddFrontier( frontier, node, entryPortId, portal );
					}

					List<OutputPort> outputPorts = node.OutputPorts;
					for ( int p = 0; p < outputPorts.Count; p++ )
					{
						if ( FeedsExclusive( graph, outputPorts[ p ], exclusive, dataCollector ) )
						{
							AddFrontier( frontier, node, outputPorts[ p ].PortId, portal );
						}
					}

					// @diogo: a Register read from inside the scope must land above it, and it has no wire consumer to say so
					if ( node is RegisterLocalVarNode registerLocalVarNode && HasExclusiveReader( registerLocalVarNode, exclusive ) )
					{
						AddFrontier( frontier, node, node.OutputPorts[ 0 ].PortId, portal );
					}
				}
			}
		}

		// @diogo: an exclusive instanced Function Input generates its parent-graph chain inside the arm, so the
		// analysis follows it out; otherwise a chain the parent graph shares elsewhere is scoped unseen (#365)
		private static void CrossFunctionInputs( List<ParentNode> closure, HashSet<ParentNode> exclusive, MasterNodeDataCollector dataCollector, Dictionary<ParentGraph, HashSet<ParentNode>> referenceSources, List<BranchFrontierEntry> frontier )
		{
			for ( int i = 0; i < closure.Count; i++ )
			{
				FunctionInput functionInput = GetCrossingInput( closure[ i ] );
				if ( functionInput != null && exclusive.Contains( functionInput ) )
				{
					FunctionNode functionNode = functionInput.Fnode;
					InputPort outerPort = functionNode.GetInput( functionInput );
					if ( outerPort.ExternalLink != null )
					{
						// @diogo: a linked port indirects into another master node's port, out of reach of the
						// analysis, so the input is hoisted like any chain that cannot be proven exclusive
						exclusive.Remove( functionInput );
						AddFrontier( frontier, functionInput, functionInput.OutputPorts[ 0 ].PortId, null );
					}
					else if ( outerPort.IsConnected )
					{
						ParentGraph cachedGraph = functionNode.ContainerGraph.ParentWindow.CustomGraph;
						functionNode.ContainerGraph.ParentWindow.CustomGraph = functionNode.OutsideGraph;
						HashSet<ParentNode> outerExclusive = AnalyzeScope( functionNode, outerPort, dataCollector, functionNode, referenceSources, frontier );
						functionNode.ContainerGraph.ParentWindow.CustomGraph = cachedGraph;
						exclusive.UnionWith( outerExclusive );
					}
				}
			}
		}

		// The Function Input when it generates through its Function Node's outer port, so its chain lives in
		// the parent graph; null for any other node, or an input that takes its own default wire
		private static FunctionInput GetCrossingInput( ParentNode node )
		{
			FunctionInput result = null;
			if ( node is FunctionInput functionInput && functionInput.Fnode != null && functionInput.Fnode.UsesOuterPort( functionInput ) )
			{
				result = functionInput;
			}
			return result;
		}

		private static bool FeedsExclusive( ParentGraph graph, OutputPort outputPort, HashSet<ParentNode> exclusive, MasterNodeDataCollector dataCollector )
		{
			bool result = false;
			List<WireReference> connections = outputPort.ExternalReferences;
			for ( int c = 0; c < connections.Count && !result; c++ )
			{
				ParentNode consumer = graph.GetNode( connections[ c ].NodeId );
				result = consumer != null && exclusive.Contains( consumer ) && !IsDeadEdge( consumer, connections[ c ].PortId, dataCollector );
			}
			return result;
		}

		private static bool HasExclusiveReader( RegisterLocalVarNode registerLocalVarNode, HashSet<ParentNode> exclusive )
		{
			bool result = false;
			List<GetLocalVarNode> readers = registerLocalVarNode.NodeReferences;
			for ( int r = 0; r < readers.Count && !result; r++ )
			{
				result = readers[ r ] != null && exclusive.Contains( readers[ r ] );
			}
			return result;
		}

		private static void AddFrontier( List<BranchFrontierEntry> frontier, ParentNode node, int outputPortId, FunctionNode portal )
		{
			for ( int i = 0; i < frontier.Count; i++ )
			{
				if ( frontier[ i ].Node == node && frontier[ i ].OutputPortId == outputPortId )
				{
					return;
				}
			}
			frontier.Add( new BranchFrontierEntry { Node = node, OutputPortId = outputPortId, Portal = portal } );
		}

		private static HashSet<ParentNode> CollectReferenceSources( ParentGraph graph )
		{
			HashSet<ParentNode> sources = new HashSet<ParentNode>();
			List<ParentNode> nodes = graph.AllNodes;
			for ( int i = 0; i < nodes.Count; i++ )
			{
				ParentNode source = GetSwitchReference( nodes[ i ] );
				if ( source != null )
				{
					sources.Add( source );
				}
			}
			return sources;
		}

		private static ParentNode GetSwitchReference( ParentNode node )
		{
			ParentNode result = null;
			if ( node is StaticSwitch staticSwitch )
			{
				result = staticSwitch.Reference;
			}
			else if ( node is ToggleSwitchNode toggleSwitchNode )
			{
				result = toggleSwitchNode.Reference;
			}
			return result;
		}

		private static bool SpansBothStages( ParentNode node )
		{
			int category = node.Category;
			bool vertexSide = UIUtils.GetCategoryInBitArray( category, MasterNodePortCategory.Vertex ) || UIUtils.GetCategoryInBitArray( category, MasterNodePortCategory.Tessellation );
			bool fragmentSide = UIUtils.GetCategoryInBitArray( category, MasterNodePortCategory.Fragment ) || UIUtils.GetCategoryInBitArray( category, MasterNodePortCategory.Debug );
			return vertexSide && fragmentSide;
		}

		private static bool ContainsHazard( IEnumerable<ParentNode> nodes )
		{
			bool result = false;
			foreach ( ParentNode node in nodes )
			{
				if ( IsDerivativeDependent( node ) )
				{
					result = true;
					break;
				}

				if ( node is FunctionNode functionNode && functionNode.FunctionGraph != null && ContainsHazard( functionNode.FunctionGraph.AllNodes ) )
				{
					result = true;
					break;
				}
			}
			return result;
		}

		public static bool IsDerivativeDependent( ParentNode node )
		{
			bool result = false;
			if ( node is SamplerNode samplerNode )
			{
				result = samplerNode.RequiresImplicitDerivatives( samplerNode.MipMode );
			}
			else if ( node is TriplanarNode || node is ParallaxOcclusionMappingNode || node is TextureArrayNode )
			{
				result = true;
			}
			else if ( node is ScreenColorNode || node is ScreenDepthNode || node is DepthFade )
			{
				// @diogo: their scene color/depth fetches sample with implicit mips outside HDRP
				result = true;
			}
			else if ( node is DdxOpNode || node is DdyOpNode || node is FWidthOpNode )
			{
				result = true;
			}
			else if ( node is CustomExpressionNode customExpressionNode )
			{
				result = ContainsDerivativeCall( customExpressionNode.Code );
			}
			return result;
		}

		private static bool ContainsDerivativeCall( string code )
		{
			bool result = false;
			if ( !string.IsNullOrEmpty( code ) )
			{
				for ( int i = 0; i < s_derivativeCalls.Length && !result; i++ )
				{
					result = code.IndexOf( s_derivativeCalls[ i ], StringComparison.Ordinal ) >= 0;
				}
			}
			return result;
		}
	}
}
