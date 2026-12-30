// Made with Amplify Shader Editor v1.9.3.2
// Available at the Unity Asset Store - http://u3d.as/y3X 
Shader "S_Outline"
{
	Properties
	{
		[PerRendererData]_MainTex("MainTex", 2D) = "white" {}
		_Width("Width", Float) = 0.03
		_Mip("Mip", Float) = 8
		_Mip1("Mip", Float) = 8
		[HideInInspector] _texcoord( "", 2D ) = "white" {}
		[HideInInspector] __dirty( "", Int ) = 1
	}

	SubShader
	{
		Tags{ "RenderType" = "Transparent"  "Queue" = "Transparent+0" "IgnoreProjector" = "True" "IsEmissive" = "true"  }
		Cull Off
		ZWrite Off
		Blend SrcAlpha OneMinusSrcAlpha
		
		CGPROGRAM
		#include "UnityShaderVariables.cginc"
		#pragma target 3.0
		#pragma surface surf Unlit keepalpha noshadow 
		struct Input
		{
			float4 vertexColor : COLOR;
			float2 uv_texcoord;
		};

		uniform sampler2D _MainTex;
		uniform float4 _MainTex_ST;
		uniform float _Width;
		float4 _MainTex_TexelSize;
		uniform float _Mip;
		uniform float _Mip1;

		inline half4 LightingUnlit( SurfaceOutput s, half3 lightDir, half atten )
		{
			return half4 ( 0, 0, 0, s.Alpha );
		}

		void surf( Input i , inout SurfaceOutput o )
		{
			#if defined(LIGHTMAP_ON) && ( UNITY_VERSION < 560 || ( defined(LIGHTMAP_SHADOW_MIXING) && !defined(SHADOWS_SHADOWMASK) && defined(SHADOWS_SCREEN) ) )//aselc
			float4 ase_lightColor = 0;
			#else //aselc
			float4 ase_lightColor = _LightColor0;
			#endif //aselc
			o.Emission = ( ase_lightColor * i.vertexColor ).rgb;
			float2 uv_MainTex = i.uv_texcoord * _MainTex_ST.xy + _MainTex_ST.zw;
			float4 tex2DNode2_g273 = tex2Dlod( _MainTex, float4( uv_MainTex, 0, 0.0) );
			float temp_output_40_0_g273 = ( ( _Width + 0.0 ) * 1.0 * _MainTex_TexelSize.x * i.vertexColor.a );
			float width41_g273 = temp_output_40_0_g273;
			float temp_output_18_0_g273 = saturate( ( ( tex2Dlod( _MainTex, float4( ( i.uv_texcoord + ( float2( 1,0 ) * width41_g273 ) ), 0, _Mip) ).a + tex2Dlod( _MainTex, float4( ( i.uv_texcoord + ( width41_g273 * float2( -1,0 ) ) ), 0, _Mip) ).a + tex2Dlod( _MainTex, float4( ( i.uv_texcoord + ( float2( 0,1 ) * width41_g273 ) ), 0, _Mip) ).a + tex2Dlod( _MainTex, float4( ( i.uv_texcoord + ( width41_g273 * float2( 0,-1 ) ) ), 0, _Mip) ).a ) + ( tex2Dlod( _MainTex, float4( ( i.uv_texcoord + ( float2( 0.7,0.7 ) * width41_g273 ) ), 0, _Mip1) ).a + tex2Dlod( _MainTex, float4( ( i.uv_texcoord + ( width41_g273 * float2( -0.7,0.7 ) ) ), 0, _Mip1) ).a + tex2Dlod( _MainTex, float4( ( i.uv_texcoord + ( float2( 0.7,-0.7 ) * width41_g273 ) ), 0, _Mip1) ).a + tex2Dlod( _MainTex, float4( ( i.uv_texcoord + ( width41_g273 * float2( -0.7,-0.7 ) ) ), 0, _Mip1) ).a ) ) );
			o.Alpha = saturate( ( tex2DNode2_g273.a + temp_output_18_0_g273 ) );
		}

		ENDCG
	}
	CustomEditor "ASEMaterialInspector"
}
/*ASEBEGIN
Version=19302
Node;AmplifyShaderEditor.LightColorNode;11;-304,-123.5;Inherit;False;0;3;COLOR;0;FLOAT3;1;FLOAT;2
Node;AmplifyShaderEditor.FunctionNode;23;-386,24.5;Inherit;False;SF_TextureOutline;1;;273;9b55777e1e65c3143b2ef39f955c9e5e;0;0;2;COLOR;0;FLOAT;34
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;5;-479.8,210.5;Inherit;False;2;2;0;FLOAT3;0,0,0;False;1;FLOAT;0;False;1;FLOAT3;0
Node;AmplifyShaderEditor.FloorOpNode;6;-315.8,243.5;Inherit;False;1;0;FLOAT3;0,0,0;False;1;FLOAT3;0
Node;AmplifyShaderEditor.SimpleDivideOpNode;7;-160.8,256.5;Inherit;False;2;0;FLOAT3;0,0,0;False;1;FLOAT;0;False;1;FLOAT3;0
Node;AmplifyShaderEditor.PosVertexDataNode;8;-803.8,156.5;Inherit;False;0;0;5;FLOAT3;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4
Node;AmplifyShaderEditor.RangedFloatNode;9;-651.8,328.5;Inherit;False;Constant;_Float0;Float 0;1;0;Create;True;0;0;0;False;0;False;50;0;0;0;0;1;FLOAT;0
Node;AmplifyShaderEditor.RangedFloatNode;10;-140,158.5;Inherit;False;Constant;_Float2;Float 2;15;0;Create;True;0;0;0;False;0;False;0;0;0;0;0;1;FLOAT;0
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;12;-105,-68.5;Inherit;False;2;2;0;COLOR;0,0,0,0;False;1;COLOR;0,0,0,0;False;1;COLOR;0
Node;AmplifyShaderEditor.StandardSurfaceOutputNode;0;51,-53;Float;False;True;-1;2;ASEMaterialInspector;0;0;Unlit;S_Outline;False;False;False;False;False;False;False;False;False;False;False;False;False;False;True;False;False;False;False;False;False;Off;2;False;;0;False;;False;0;False;;0;False;;False;0;Custom;0.5;True;False;0;False;Transparent;;Transparent;All;12;all;True;True;True;True;0;False;;False;0;False;;255;False;;255;False;;0;False;;0;False;;0;False;;0;False;;0;False;;0;False;;0;False;;0;False;;False;2;15;10;25;False;0.5;False;2;5;False;;10;False;;0;0;False;;0;False;;0;False;;0;False;;0;False;0;0,0,0,0;VertexOffset;True;False;Cylindrical;False;True;Absolute;0;;0;-1;-1;-1;0;False;0;0;False;;-1;0;False;;0;0;0;False;0.1;False;;0;False;;False;16;0;FLOAT3;0,0,0;False;1;FLOAT3;0,0,0;False;2;FLOAT3;0,0,0;False;3;FLOAT;0;False;4;FLOAT;0;False;6;FLOAT3;0,0,0;False;7;FLOAT3;0,0,0;False;8;FLOAT;0;False;9;FLOAT;0;False;10;FLOAT;0;False;13;FLOAT3;0,0,0;False;11;FLOAT3;0,0,0;False;12;FLOAT3;0,0,0;False;16;FLOAT4;0,0,0,0;False;14;FLOAT4;0,0,0,0;False;15;FLOAT3;0,0,0;False;0
WireConnection;5;0;8;0
WireConnection;5;1;9;0
WireConnection;6;0;5;0
WireConnection;7;0;6;0
WireConnection;7;1;9;0
WireConnection;12;0;11;0
WireConnection;12;1;23;0
WireConnection;0;2;12;0
WireConnection;0;9;23;34
ASEEND*/
//CHKSM=390A43E7AFF7A2570A001A8F1871850FCCF0D54F