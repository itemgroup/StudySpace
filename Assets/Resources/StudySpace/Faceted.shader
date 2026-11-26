Shader "StudySpace/Faceted"
{
    Properties
    {
        _Color ("Outfit color", Color) = (1,1,1,1)
        _DepthOffset ("Illustrated furniture occlusion", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            fixed4 _Color;
            float _DepthOffset;
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; };
            struct v2f { float4 position : SV_POSITION; float light : TEXCOORD0; };
            v2f vert(appdata input)
            {
                v2f output;
                float4 worldPosition = mul(unity_ObjectToWorld, input.vertex);
                worldPosition.z += _DepthOffset;
                output.position = mul(UNITY_MATRIX_VP, worldPosition);
                float3 normal = UnityObjectToWorldNormal(input.normal);
                output.light = 0.52 + 0.48 * saturate(dot(normalize(normal), normalize(float3(-0.4, 0.7, -0.65))));
                return output;
            }
            fixed4 frag(v2f input) : SV_Target { return fixed4(_Color.rgb * input.light, 1); }
            ENDCG
        }
    }
}
