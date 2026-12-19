// URP-compatible unlit kept in Boot Resources (not Addressables).
// Built-in CGPROGRAM shaders do not draw under URP on WebGL — that left the Starship invisible.
Shader "TT/WebGLUnlit"
{
    Properties
    {
        [MainColor] _BaseColor("Color", Color) = (1, 1, 1, 1)
        _Color("Color", Color) = (1, 1, 1, 1)
    }
    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
            "RenderPipeline" = "UniversalPipeline"
        }
        Pass
        {
            // No LightMode: URP treats this as SRPDefaultUnlit. That pass is drawn in
            // forward (WebGL) and in the deferred forward-only list. UniversalForward
            // alone is skipped while the renderer is deferred, which hid the Starship.
            Name "ForwardUnlit"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            // Do not enable GPU instancing on this material in the WebGL player.
            // The instanced variant is stripped from the player, and enableInstancing then draws nothing.
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _Color;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                float ndl = saturate(dot(n, float3(0.35, 0.85, 0.25)) * 0.5 + 0.5);
                float4 c = _BaseColor.a > 0.001 ? _BaseColor : _Color;
                return half4(c.rgb * (0.45 + 0.55 * ndl), 1);
            }
            ENDHLSL
        }
        Pass
        {
            // Forward draws this. The untagged pass above is what a deferred renderer draws.
            // WebGL falls back from deferred to forward, and a single LightMode used to be skipped.
            Name "ForwardUnlitForward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _Color;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                float ndl = saturate(dot(n, float3(0.35, 0.85, 0.25)) * 0.5 + 0.5);
                float4 c = _BaseColor.a > 0.001 ? _BaseColor : _Color;
                return half4(c.rgb * (0.45 + 0.55 * ndl), 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
