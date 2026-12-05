// Runtime-tinted climate sky (PK item 18 sky pass). The material is instanced in play; this file is the shader only.
Shader "Hidden/TT/ClimateSkybox"
{
    Properties
    {
        _ZenithColor ("Zenith", Color) = (0.82, 0.58, 0.30, 1)
        _HorizonColor ("Horizon", Color) = (0.78, 0.60, 0.42, 1)
        _GroundColor ("Ground", Color) = (0.42, 0.25, 0.16, 1)
        _SunColor ("Sun", Color) = (1.0, 0.96, 0.85, 1)
        _SunsetColor ("Sunset", Color) = (0.45, 0.62, 0.88, 1)
        _SunDir ("Sun Dir", Vector) = (0.35, 0.55, 0.75, 0)
        _SunSize ("Sun Size", Float) = 0.035
        _SunsetSpread ("Sunset Spread", Float) = 0.4
        _Exposure ("Exposure", Float) = 1.1
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float3 _ZenithColor;
            float3 _HorizonColor;
            float3 _GroundColor;
            float3 _SunColor;
            float3 _SunsetColor;
            float3 _SunDir;
            float _SunSize;
            float _SunsetSpread;
            float _Exposure;

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 dir : TEXCOORD0;
            };

            v2f vert(float4 vertex : POSITION)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(vertex);
                o.dir = vertex.xyz;
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                float3 dir = normalize(i.dir);
                float elev = dir.y;
                float3 col;
                if (elev >= 0.0)
                {
                    float t = pow(saturate(elev), 0.55);
                    col = lerp(_HorizonColor, _ZenithColor, t);
                }
                else
                {
                    float t = pow(saturate(-elev), 0.45);
                    col = lerp(_HorizonColor, _GroundColor, t);
                }

                float3 sunDir = _SunDir;
                float sunLen = length(sunDir);
                if (sunLen < 1e-4)
                    sunDir = float3(0.35, 0.55, 0.75);
                else
                    sunDir = sunDir / sunLen;

                float mu = saturate(dot(dir, sunDir));
                float sun = smoothstep(1.0 - _SunSize * 0.55, 1.0 - _SunSize * 0.08, mu);
                col += _SunColor * sun * 2.4;

                // Bloom around the sun at the horizon: blue on barren Mars, warm on a living world.
                float horizon = saturate(1.0 - abs(elev) * 2.8);
                float spread = saturate(_SunsetSpread);
                float bloom = pow(mu, lerp(32.0, 6.0, spread)) * horizon;
                col = lerp(col, _SunsetColor, saturate(bloom * 0.9));
                col *= _Exposure;
                return half4(col, 1);
            }
            ENDCG
        }
    }
    FallBack Off
}
