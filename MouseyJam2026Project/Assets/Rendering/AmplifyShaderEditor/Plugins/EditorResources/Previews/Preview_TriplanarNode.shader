Shader "Hidden/TriplanarNode"
{
	Properties
	{
		_A ("_TopTex", 2D) = "white" {}
		_B ("_MidTex", 2D) = "white" {}
		_C ("_BotTex", 2D) = "white" {}
		_D ("_Tilling", 2D) = "white" {}
		_E ("_Falloff", 2D) = "white" {}
	}
	SubShader
	{
		Pass
		{
			CGPROGRAM
			#pragma vertex vert_img
			#pragma fragment frag
			#pragma target 3.0
			#include "UnityCG.cginc"
			#include "Preview.cginc"
			#include "UnityStandardUtils.cginc"

			sampler2D _A;		
			sampler2D _B;
			sampler2D _C;
			sampler2D _D;
			sampler2D _E;
			float _IsNormal;
			float _IsTangent;
			float _IsSpherical;
			float _IsBiplanar;

			inline float3 TriplanarSamplingCNF( sampler2D topTexMap, sampler2D midTexMap, sampler2D botTexMap, float3 worldPos, float3 worldNormal, float falloff, float tilling )
			{
				float3 projNormal = ( pow( max( abs( worldNormal ), 1e-5 ), falloff ) );
				projNormal /= projNormal.x + projNormal.y + projNormal.z;
				float3 nsign = sign( worldNormal );
				float negProjNormalY = max( 0, projNormal.y * -nsign.y );
				projNormal.y = max( 0, projNormal.y * nsign.y );
				half4 xNorm; half4 yNorm; half4 yNormN; half4 zNorm;
				xNorm = ( tex2D( midTexMap, tilling * worldPos.zy * float2( nsign.x, 1.0 ) ) );
				yNorm = ( tex2D( topTexMap, tilling * worldPos.xz * float2( nsign.y, 1.0 ) ) );
				yNormN = ( tex2D( botTexMap, tilling * worldPos.xz * float2( nsign.y, 1.0 ) ) );
				zNorm = ( tex2D( midTexMap, tilling * worldPos.xy * float2( -nsign.z, 1.0 ) ) );
				xNorm.xyz = half3( UnpackNormal( xNorm ).xy * float2( nsign.x, 1.0 ) + worldNormal.zy, worldNormal.x ).zyx;
				yNorm.xyz = half3( UnpackNormal( yNorm ).xy * float2( nsign.y, 1.0 ) + worldNormal.xz, worldNormal.y ).xzy;
				zNorm.xyz = half3( UnpackNormal( zNorm ).xy * float2( -nsign.z, 1.0 ) + worldNormal.xy, worldNormal.z ).xyz;
				yNormN.xyz = half3( UnpackNormal( yNormN ).xy * float2( nsign.y, 1.0 ) + worldNormal.xz, worldNormal.y ).xzy;
				return normalize( xNorm.xyz * projNormal.x + yNorm.xyz * projNormal.y + yNormN.xyz * negProjNormalY + zNorm.xyz * projNormal.z );
			}

			inline float4 TriplanarSamplingCF( sampler2D topTexMap, sampler2D midTexMap, sampler2D botTexMap, float3 worldPos, float3 worldNormal, float falloff, float tilling )
			{
				float3 projNormal = ( pow( max( abs( worldNormal ), 1e-5 ), falloff ) );
				projNormal /= projNormal.x + projNormal.y + projNormal.z;
				float3 nsign = sign( worldNormal );
				float negProjNormalY = max( 0, projNormal.y * -nsign.y );
				projNormal.y = max( 0, projNormal.y * nsign.y );
				half4 xNorm; half4 yNorm; half4 yNormN; half4 zNorm;
				xNorm = ( tex2D( midTexMap, tilling * worldPos.zy * float2( nsign.x, 1.0 ) ) );
				yNorm = ( tex2D( topTexMap, tilling * worldPos.xz * float2( nsign.y, 1.0 ) ) );
				yNormN = ( tex2D( botTexMap, tilling * worldPos.xz * float2( nsign.y, 1.0 ) ) );
				zNorm = ( tex2D( midTexMap, tilling * worldPos.xy * float2( -nsign.z, 1.0 ) ) );
				return xNorm * projNormal.x + yNorm * projNormal.y + yNormN * negProjNormalY + zNorm * projNormal.z;
			}

			inline float3 BiplanarSamplingCNF( sampler2D topTexMap, sampler2D midTexMap, sampler2D botTexMap, float3 worldPos, float3 worldNormal, float falloff, float tilling )
			{
				float3 dpdx = ddx( worldPos );
				float3 dpdy = ddy( worldPos );
				float3 nsign = sign( worldNormal );
				float3 absNormal = abs( worldNormal * rsqrt( max( dot( worldNormal, worldNormal ), 1e-12 ) ) );
				int ma = ( absNormal.x > absNormal.y && absNormal.x > absNormal.z ) ? 0 : ( ( absNormal.y > absNormal.z ) ? 1 : 2 );
				int mi = ( absNormal.x <= absNormal.y && absNormal.x <= absNormal.z ) ? 0 : ( ( absNormal.y <= absNormal.z ) ? 1 : 2 );
				int me = 3 - ma - mi;
				float2 signMa = ( ma == 0 ) ? float2( nsign.x, 1.0 ) : ( ( ma == 1 ) ? float2( nsign.y, 1.0 ) : float2( -nsign.z, 1.0 ) );
				float2 uvMa = ( ( ma == 0 ) ? worldPos.zy : ( ( ma == 1 ) ? worldPos.xz : worldPos.xy ) ) * signMa;
				float2 dxMa = ( ( ma == 0 ) ? dpdx.zy : ( ( ma == 1 ) ? dpdx.xz : dpdx.xy ) ) * signMa;
				float2 dyMa = ( ( ma == 0 ) ? dpdy.zy : ( ( ma == 1 ) ? dpdy.xz : dpdy.xy ) ) * signMa;
				float2 signMe = ( me == 0 ) ? float2( nsign.x, 1.0 ) : ( ( me == 1 ) ? float2( nsign.y, 1.0 ) : float2( -nsign.z, 1.0 ) );
				float2 uvMe = ( ( me == 0 ) ? worldPos.zy : ( ( me == 1 ) ? worldPos.xz : worldPos.xy ) ) * signMe;
				float2 dxMe = ( ( me == 0 ) ? dpdx.zy : ( ( me == 1 ) ? dpdx.xz : dpdx.xy ) ) * signMe;
				float2 dyMe = ( ( me == 0 ) ? dpdy.zy : ( ( me == 1 ) ? dpdy.xz : dpdy.xy ) ) * signMe;
				float wMa = ( ( ma == 0 ) ? absNormal.x : ( ( ma == 1 ) ? absNormal.y : absNormal.z ) );
				float wMe = ( ( me == 0 ) ? absNormal.x : ( ( me == 1 ) ? absNormal.y : absNormal.z ) );
				float2 projWeight = saturate( ( float2( wMa, wMe ) - 0.5773 ) / ( 1.0 - 0.5773 ) );
				float weightMe = pow( projWeight.y / max( projWeight.x, 1e-5 ), max( falloff, 1e-3 ) );
				projWeight = float2( 1.0, weightMe ) / ( 1.0 + weightMe );
				half4 sampleMa;
				UNITY_BRANCH if ( ma != 1 ) { sampleMa = tex2Dgrad( midTexMap, tilling * uvMa, tilling * dxMa, tilling * dyMa ); }
				else { UNITY_BRANCH if ( nsign.y >= 0 ) { sampleMa = tex2Dgrad( topTexMap, tilling * uvMa, tilling * dxMa, tilling * dyMa ); } else { sampleMa = tex2Dgrad( botTexMap, tilling * uvMa, tilling * dxMa, tilling * dyMa ); } }
				half4 sampleMe;
				UNITY_BRANCH if ( me != 1 ) { sampleMe = tex2Dgrad( midTexMap, tilling * uvMe, tilling * dxMe, tilling * dyMe ); }
				else { UNITY_BRANCH if ( nsign.y >= 0 ) { sampleMe = tex2Dgrad( topTexMap, tilling * uvMe, tilling * dxMe, tilling * dyMe ); } else { sampleMe = tex2Dgrad( botTexMap, tilling * uvMe, tilling * dxMe, tilling * dyMe ); } }
				half3 unpackMa = UnpackNormal( sampleMa );
				half3 unpackMe = UnpackNormal( sampleMe );
				float3 tnMa = float3( unpackMa.xy * signMa + ( ( ma == 0 ) ? worldNormal.zy : ( ( ma == 1 ) ? worldNormal.xz : worldNormal.xy ) ), ( ( ma == 0 ) ? worldNormal.x : ( ( ma == 1 ) ? worldNormal.y : worldNormal.z ) ) );
				float3 nMa = ( ma == 0 ) ? tnMa.zyx : ( ( ma == 1 ) ? tnMa.xzy : tnMa.xyz );
				float3 tnMe = float3( unpackMe.xy * signMe + ( ( me == 0 ) ? worldNormal.zy : ( ( me == 1 ) ? worldNormal.xz : worldNormal.xy ) ), ( ( me == 0 ) ? worldNormal.x : ( ( me == 1 ) ? worldNormal.y : worldNormal.z ) ) );
				float3 nMe = ( me == 0 ) ? tnMe.zyx : ( ( me == 1 ) ? tnMe.xzy : tnMe.xyz );
				return normalize( nMa * projWeight.x + nMe * projWeight.y );
			}

			inline float4 BiplanarSamplingCF( sampler2D topTexMap, sampler2D midTexMap, sampler2D botTexMap, float3 worldPos, float3 worldNormal, float falloff, float tilling )
			{
				float3 dpdx = ddx( worldPos );
				float3 dpdy = ddy( worldPos );
				float3 nsign = sign( worldNormal );
				float3 absNormal = abs( worldNormal * rsqrt( max( dot( worldNormal, worldNormal ), 1e-12 ) ) );
				int ma = ( absNormal.x > absNormal.y && absNormal.x > absNormal.z ) ? 0 : ( ( absNormal.y > absNormal.z ) ? 1 : 2 );
				int mi = ( absNormal.x <= absNormal.y && absNormal.x <= absNormal.z ) ? 0 : ( ( absNormal.y <= absNormal.z ) ? 1 : 2 );
				int me = 3 - ma - mi;
				float2 signMa = ( ma == 0 ) ? float2( nsign.x, 1.0 ) : ( ( ma == 1 ) ? float2( nsign.y, 1.0 ) : float2( -nsign.z, 1.0 ) );
				float2 uvMa = ( ( ma == 0 ) ? worldPos.zy : ( ( ma == 1 ) ? worldPos.xz : worldPos.xy ) ) * signMa;
				float2 dxMa = ( ( ma == 0 ) ? dpdx.zy : ( ( ma == 1 ) ? dpdx.xz : dpdx.xy ) ) * signMa;
				float2 dyMa = ( ( ma == 0 ) ? dpdy.zy : ( ( ma == 1 ) ? dpdy.xz : dpdy.xy ) ) * signMa;
				float2 signMe = ( me == 0 ) ? float2( nsign.x, 1.0 ) : ( ( me == 1 ) ? float2( nsign.y, 1.0 ) : float2( -nsign.z, 1.0 ) );
				float2 uvMe = ( ( me == 0 ) ? worldPos.zy : ( ( me == 1 ) ? worldPos.xz : worldPos.xy ) ) * signMe;
				float2 dxMe = ( ( me == 0 ) ? dpdx.zy : ( ( me == 1 ) ? dpdx.xz : dpdx.xy ) ) * signMe;
				float2 dyMe = ( ( me == 0 ) ? dpdy.zy : ( ( me == 1 ) ? dpdy.xz : dpdy.xy ) ) * signMe;
				float wMa = ( ( ma == 0 ) ? absNormal.x : ( ( ma == 1 ) ? absNormal.y : absNormal.z ) );
				float wMe = ( ( me == 0 ) ? absNormal.x : ( ( me == 1 ) ? absNormal.y : absNormal.z ) );
				float2 projWeight = saturate( ( float2( wMa, wMe ) - 0.5773 ) / ( 1.0 - 0.5773 ) );
				float weightMe = pow( projWeight.y / max( projWeight.x, 1e-5 ), max( falloff, 1e-3 ) );
				projWeight = float2( 1.0, weightMe ) / ( 1.0 + weightMe );
				half4 sampleMa;
				UNITY_BRANCH if ( ma != 1 ) { sampleMa = tex2Dgrad( midTexMap, tilling * uvMa, tilling * dxMa, tilling * dyMa ); }
				else { UNITY_BRANCH if ( nsign.y >= 0 ) { sampleMa = tex2Dgrad( topTexMap, tilling * uvMa, tilling * dxMa, tilling * dyMa ); } else { sampleMa = tex2Dgrad( botTexMap, tilling * uvMa, tilling * dxMa, tilling * dyMa ); } }
				half4 sampleMe;
				UNITY_BRANCH if ( me != 1 ) { sampleMe = tex2Dgrad( midTexMap, tilling * uvMe, tilling * dxMe, tilling * dyMe ); }
				else { UNITY_BRANCH if ( nsign.y >= 0 ) { sampleMe = tex2Dgrad( topTexMap, tilling * uvMe, tilling * dxMe, tilling * dyMe ); } else { sampleMe = tex2Dgrad( botTexMap, tilling * uvMe, tilling * dxMe, tilling * dyMe ); } }
				return sampleMa * projWeight.x + sampleMe * projWeight.y;
			}

			float4 frag( v2f_img i ) : SV_Target
			{
				float3 vertexPos = PreviewFragmentPositionOS( i.uv );
				float3 normal = PreviewFragmentNormalOS( i.uv );
				float3 worldNormal = UnityObjectToWorldNormal(normal);
				float3 worldPos = mul(unity_ObjectToWorld, vertexPos).xyz;

				float falloff = tex2D( _E, vertexPos.xy ).r;
				float tilling = tex2D( _D, vertexPos.xy ).r * 0.625;
				float4 triplanar = 1;

				if ( _IsNormal == 1 ) {
					float3 tangent = PreviewFragmentTangentOS( i.uv );
					float3 worldTangent = UnityObjectToWorldDir(tangent);
					float tangentSign = -1;
					float3 worldBinormal = normalize( cross(worldNormal, worldTangent) * tangentSign);
					float3x3 worldToTangent = float3x3( worldTangent, worldBinormal, worldNormal );
					if ( _IsBiplanar > 0.5 )
					{
						if ( _IsSpherical == 1 )
							triplanar.xyz = BiplanarSamplingCNF( _A, _A, _A, worldPos, worldNormal, falloff, tilling );
						else
							triplanar.xyz = BiplanarSamplingCNF( _A, _B, _C, worldPos, worldNormal, falloff, tilling );
					}
					else
					if ( _IsSpherical == 1 )
						triplanar.xyz = TriplanarSamplingCNF( _A, _A, _A, worldPos, worldNormal, falloff, tilling );
					else
						triplanar.xyz = TriplanarSamplingCNF( _A, _B, _C, worldPos, worldNormal, falloff, tilling );
					
					if( _IsTangent == 1 )
						triplanar.xyz = mul( worldToTangent, triplanar.xyz );
				}
				else 
				{
					if ( _IsBiplanar > 0.5 )
					{
						if ( _IsSpherical == 1 )
							triplanar = BiplanarSamplingCF( _A, _A, _A, worldPos, worldNormal, falloff, tilling );
						else
							triplanar = BiplanarSamplingCF( _A, _B, _C, worldPos, worldNormal, falloff, tilling );
					}
					else
					if ( _IsSpherical == 1 )
						triplanar = TriplanarSamplingCF( _A, _A, _A, worldPos, worldNormal, falloff, tilling );
					else
						triplanar = TriplanarSamplingCF( _A, _B, _C, worldPos, worldNormal, falloff, tilling );
				}

				return triplanar;
			}
			ENDCG
		}
	}
}
