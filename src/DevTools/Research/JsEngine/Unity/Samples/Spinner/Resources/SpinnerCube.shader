// Colours a cube by the place on it, without light: for the built-in pipeline and for URP. It lies in Resources, so every player has it.
Shader "JsEngine/Spinner Cube"
{
	SubShader
	{
		Pass
		{
			CGPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#include "UnityCG.cginc"

			struct v2f { float4 position : SV_POSITION; float3 color : TEXCOORD0; };

			v2f vert(float4 vertex : POSITION)
			{
				v2f o;
				o.position = UnityObjectToClipPos(vertex);
				o.color = vertex.xyz * 0.7 + 0.55;
				return o;
			}

			float4 frag(v2f i) : SV_Target { return float4(i.color, 1); }
			ENDCG
		}
	}
}
