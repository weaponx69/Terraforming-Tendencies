Shader "Hidden/TT/MarsGlobe3D"
{
    Properties
    {
        _MainTex ("Mars Albedo", 2D) = "white" {}
        _HeightTex ("Mars Elevation", 2D) = "gray" {}
        _Color ("Tint", Color) = (1,1,1,1)
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" }
        Cull Off
        Lighting Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
            };

            sampler2D _MainTex;
            sampler2D _HeightTex;
            fixed4 _Color;

            float4 _RotX;
            float4 _RotY;
            float4 _RotZ;
            float _Aspect;
            float _CamDist;
            float _FovTan;
            float _WaterLevel;
            float _SeaLevel;
            float _PlantsLevel;
            float _AirLevel;
            float _IceLevel;
            float _EqThawLevel;
            float _MicrobeLevel;
            float _AmberHazeLevel;
            float4 _AerogelPos;
            float _TimeSec;
            float4 _SunDir;

            float4 _CityPos0;
            float4 _CityPos1;
            float4 _CityPos2;
            float4 _CityPos3;
            float4 _CityPos4;
            float4 _CityPos5;

            v2f vert(appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color * _Color;
                return o;
            }

            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float3 renderStars(float2 uv, float aspect)
            {
                float2 p = float2(uv.x * aspect, uv.y) * 95.0;
                float2 id = floor(p);
                float2 gv = frac(p) - 0.5;
                float h = hash21(id);
                float star = 0.0;
                if (h > 0.965)
                {
                    float2 off = float2(hash21(id + 7.1), hash21(id + 13.7)) - 0.5;
                    float d = length(gv - off * 0.65);
                    float twinkle = 0.78 + 0.22 * sin(_TimeSec * (1.5 + h * 4.0) + h * 31.4);
                    star = smoothstep(0.14, 0.0, d) * twinkle * (0.45 + 0.55 * frac(h * 73.1));
                }
                float3 starCol = lerp(float3(0.75, 0.88, 1.0), float3(1.0, 0.90, 0.76), frac(h * 19.3));
                return starCol * star;
            }

            float cityCluster(float3 pLocal, float4 cityPos)
            {
                if (cityPos.w <= 0.001) return 0.0;
                float d = acos(clamp(dot(pLocal, cityPos.xyz), -1.0, 1.0));
                float core = exp(-(d * d) / (0.045 * 0.045));
                float halo = exp(-(d * d) / (0.115 * 0.115)) * 0.45;
                return (core + halo) * cityPos.w;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 ndc = i.uv * 2.0 - 1.0;

                // Deep space tactical navy backdrop + subtle vignette + starfield
                float rad = length(float2(ndc.x * _Aspect * 0.55, ndc.y));
                float3 bg = lerp(float3(0.032, 0.062, 0.115), float3(0.012, 0.022, 0.048), saturate(rad * 0.85));
                bg += renderStars(i.uv, _Aspect);

                // Camera ray in view space: camera at (0, 0, -_CamDist), looking toward +Z
                float3 ro = float3(0.0, 0.0, -_CamDist);
                float3 rd = normalize(float3(ndc.x * _Aspect * _FovTan, ndc.y * _FovTan, 1.0));

                // Ray-sphere intersection against unit sphere at origin
                float b = dot(ro, rd);
                float c = dot(ro, ro) - 1.0;
                float disc = b * b - c;

                // Closest approach distance to sphere center (for outer atmospheric glow & orbital ring)
                float tClosest = max(0.0, -b);
                float closestDist = length(ro + rd * tClosest);

                // Atmosphere color transitions from dusty Mars amber-rust to vibrant blue as Air rises;
                // Polar CO2 frost sublimation adds a warm golden-amber haze boost in Age I.
                float3 thinAtm = lerp(float3(0.86, 0.44, 0.24), float3(0.98, 0.66, 0.30), saturate(_AmberHazeLevel));
                float3 thickAtm = float3(0.24, 0.68, 1.00);
                float3 atmColor = lerp(thinAtm, thickAtm, saturate(_AirLevel));

                float3 sunDir = normalize(_SunDir.xyz);

                if (disc < 0.0)
                {
                    // Outer atmospheric halo
                    float alt = max(0.0, closestDist - 1.0);
                    float haloStrength = lerp(0.55, 1.05, saturate(_AirLevel));
                    float halo = exp(-alt * lerp(22.0, 13.5, saturate(_AirLevel))) * haloStrength;
                    float3 limbDir = normalize(ro + rd * tClosest);
                    float sunMod = smoothstep(-0.35, 0.65, dot(limbDir, sunDir));
                    float3 col = bg + atmColor * halo * (0.28 + 0.72 * sunMod);

                    // Subtle XCOM 2 tactical orbital ring around Mars
                    float ringDist = abs(closestDist - 1.135);
                    float ring = smoothstep(0.0085, 0.0015, ringDist);
                    float ang = atan2(limbDir.y, limbDir.x);
                    float dash = step(0.25, frac((ang / 6.2831853) * 36.0 + _TimeSec * 0.015));
                    float3 ringCol = lerp(float3(0.22, 0.56, 0.85), float3(0.95, 0.72, 0.28), 0.35);
                    col += ringCol * ring * (0.14 + 0.16 * dash);

                    return fixed4(col, 1.0) * i.color;
                }

                // Hit the 3D Mars sphere
                float tHit = -b - sqrt(disc);
                float3 hitView = ro + rd * tHit;
                float3 nView = normalize(hitView);

                // Transform into planet-local coordinates using exact 3x3 rotation matrix from C#
                float3 pLocal = float3(
                    dot(_RotX.xyz, nView),
                    dot(_RotY.xyz, nView),
                    dot(_RotZ.xyz, nView)
                );
                pLocal = normalize(pLocal);

                // Equirectangular UV: lon in [-pi, pi] -> u in [0, 1], lat in [-pi/2, pi/2] -> v in [0, 1]
                float lon = atan2(pLocal.x, -pLocal.z);
                float lat = asin(clamp(pLocal.y, -1.0, 1.0));
                float u = lon / 6.2831853 + 0.5;
                float v = lat / 3.14159265 + 0.5;
                float2 mapUV = float2(u, v);

                float3 albedo = tex2D(_MainTex, mapUV).rgb;
                float elev = tex2D(_HeightTex, mapUV).r;

                // Subtle MOLA relief normal perturbation
                float du = 1.0 / 512.0;
                float dv = 1.0 / 256.0;
                float hR = tex2D(_HeightTex, float2(frac(u + du), v)).r;
                float hU = tex2D(_HeightTex, float2(u, saturate(v + dv))).r;
                float3 tangentE = normalize(float3(cos(lon), 0.0, sin(lon)));
                float3 tangentN = normalize(cross(tangentE, pLocal));
                float3 nLocalBump = normalize(pLocal + (tangentE * (elev - hR) + tangentN * (elev - hU)) * 2.2);
                // Rotate bumped normal back to view space (transpose of _Rot)
                float3 nBumpView = normalize(
                    _RotX.xyz * nLocalBump.x +
                    _RotY.xyz * nLocalBump.y +
                    _RotZ.xyz * nLocalBump.z
                );

                // Dynamic Polar Ice Caps (recede as Mars warms)
                float absLatDeg = abs(lat) * 57.29578;
                float iceEdge = lerp(80.5, 69.0, saturate(_IceLevel)) + (elev - 0.5) * 8.0;
                float polarMask = smoothstep(iceEdge - 3.5, iceEdge + 3.5, absLatDeg);
                float3 iceCol = float3(0.90, 0.94, 0.98);
                float3 surfCol = lerp(albedo, iceCol, polarMask * 0.82);

                // Dynamic Oceans filling lowest Martian basins first (Hellas Planitia & Vastitas Borealis)
                float seaLevel = lerp(0.02, 0.54, pow(saturate(_WaterLevel), 0.78));
                float waterDepth = saturate((seaLevel - elev) / max(0.001, seaLevel));
                float oceanMask = (_WaterLevel > 0.008) ? smoothstep(0.0, 0.045, seaLevel - elev) : 0.0;
                if (_SeaLevel > 0.0)
                {
                    // Realistic model: sea level matches the actual share of Mars under water.
                    seaLevel = _SeaLevel;
                    // Smooth the quantized elevation so coastlines are soft instead of blocky.
                    float seaElev = elev * 2.0;
                    float2 o = float2(1.5 / 512.0, 1.5 / 256.0);
                    seaElev += tex2D(_HeightTex, float2(frac(u + o.x), v)).r + tex2D(_HeightTex, float2(frac(u - o.x), v)).r;
                    seaElev += tex2D(_HeightTex, float2(u, saturate(v + o.y))).r + tex2D(_HeightTex, float2(u, saturate(v - o.y))).r;
                    seaElev += tex2D(_HeightTex, float2(frac(u + o.x), saturate(v + o.y))).r + tex2D(_HeightTex, float2(frac(u - o.x), saturate(v - o.y))).r;
                    seaElev += tex2D(_HeightTex, float2(frac(u + o.x), saturate(v - o.y))).r + tex2D(_HeightTex, float2(frac(u - o.x), saturate(v + o.y))).r;
                    seaElev *= 0.1;
                    float edge = 0.0015;
                    waterDepth = saturate((seaLevel - seaElev) / 0.012);
                    oceanMask = smoothstep(-edge, edge, seaLevel - seaElev);
                }

                float3 deepOcean = float3(0.04, 0.16, 0.36);
                float3 midOcean = float3(0.10, 0.36, 0.62);
                float3 shallowShore = float3(0.24, 0.64, 0.74);
                float3 oceanCol = lerp(shallowShore, midOcean, smoothstep(0.0, 0.25, waterDepth));
                oceanCol = lerp(oceanCol, deepOcean, smoothstep(0.22, 0.85, waterDepth));

                // Dynamic Vegetation spreading along coastlines, valleys, and warm mid-latitudes
                float coastBand = smoothstep(0.32, 0.0, max(0.0, elev - seaLevel));
                float latWarmth = smoothstep(66.0, 26.0, absLatDeg);
                float vegStrength = saturate(_PlantsLevel) * (0.35 + 0.65 * coastBand) * latWarmth * (1.0 - polarMask);
                float vegDetail = smoothstep(0.20, 0.65, albedo.r * 0.6 + (1.0 - elev) * 0.55);
                float vegMask = saturate(vegStrength * (0.65 + 0.55 * vegDetail) * 1.15) * (1.0 - oceanMask);
                float3 vegCol = lerp(float3(0.14, 0.36, 0.19), float3(0.28, 0.54, 0.24), vegDetail);
                surfCol = lerp(surfCol, vegCol, vegMask * 0.86);

                // Age I: Wild pioneer microbe bloom (organic dark-olive / muted teal-cyan tint in warmed low basins)
                if (_MicrobeLevel > 0.005)
                {
                    float mbLat = smoothstep(46.0, 12.0, absLatDeg);
                    float mbElev = smoothstep(0.18, 0.04, elev);
                    float mbDetail = smoothstep(0.28, 0.72, albedo.r * 0.55 + (1.0 - elev) * 0.45);
                    float mbMask = saturate(_MicrobeLevel) * mbLat * mbElev * mbDetail * (1.0 - polarMask) * (1.0 - oceanMask);
                    float3 mbCol = lerp(float3(0.16, 0.25, 0.18), float3(0.14, 0.34, 0.30), mbDetail);
                    surfCol = lerp(surfCol, mbCol, mbMask * 0.42);
                }

                // Age I: First equatorial thaw (crisp seasonal meltwater pockets in deepest equatorial/southern basins)
                float thawMask = 0.0;
                if (_EqThawLevel > 0.005)
                {
                    float latDegSigned = lat * 57.29578;
                    float eqWindow = smoothstep(14.0, -4.0, latDegSigned) * smoothstep(-52.0, -34.0, latDegSigned);
                    float deepBasin = smoothstep(0.068, 0.024, elev);
                    // Valles Marineris canyon floor pocket (-13S, -65W) & Hellas Planitia floor (-42S, +70E) + equatorial craters
                    float3 vmCenter = normalize(float3(-0.883, -0.225, -0.411));
                    float3 hellasCenter = normalize(float3(0.698, -0.669, -0.254));
                    float3 eqCenter = normalize(float3(0.715, -0.105, -0.691));
                    float vmPocket = smoothstep(0.14, 0.04, acos(clamp(dot(pLocal, vmCenter), -1.0, 1.0))) * smoothstep(0.22, 0.06, elev);
                    float hellasPocket = smoothstep(0.18, 0.06, acos(clamp(dot(pLocal, hellasCenter), -1.0, 1.0))) * smoothstep(0.14, 0.02, elev);
                    float eqPocket = smoothstep(0.11, 0.03, acos(clamp(dot(pLocal, eqCenter), -1.0, 1.0))) * smoothstep(0.16, 0.05, elev);
                    float basinPockets = saturate(eqWindow * deepBasin + vmPocket * 0.9 + hellasPocket + eqPocket * 0.85);
                    thawMask = saturate(_EqThawLevel) * basinPockets * (1.0 - polarMask) * (1.0 - oceanMask);
                    float3 thawCol = lerp(float3(0.09, 0.36, 0.56), float3(0.20, 0.62, 0.78), saturate(basinPockets));
                    surfCol = lerp(surfCol, thawCol, thawMask * 0.86);
                }

                // Age I: First Aerogel oasis (crisp translucent sunlit silica-aerogel dome cluster near Landing Basin)
                float aeroMask = 0.0;
                if (_AerogelPos.w > 0.005)
                {
                    float dAero = acos(clamp(dot(pLocal, _AerogelPos.xyz), -1.0, 1.0));
                    float patchCore = smoothstep(0.034, 0.014, dAero);
                    float patchRim = smoothstep(0.040, 0.030, dAero) * (1.0 - smoothstep(0.028, 0.018, dAero));
                    aeroMask = saturate(patchCore * 0.68 + patchRim * 0.95) * _AerogelPos.w;
                    float3 aeroCol = lerp(float3(0.50, 0.88, 0.96), float3(0.92, 0.99, 1.0), patchRim * 0.85);
                    surfCol = lerp(surfCol, aeroCol, aeroMask * 0.82);
                }

                // Blend ocean on top of terrain
                surfCol = lerp(surfCol, oceanCol, oceanMask);
                float3 finalNormal = normalize(lerp(nBumpView, nView, saturate(oceanMask * 0.85 + thawMask * 0.55 + aeroMask * 0.45)));

                // Subtle high-altitude clouds when atmosphere + water are developed
                float cloudAmt = smoothstep(0.25, 0.90, _AirLevel) * smoothstep(0.15, 0.85, _WaterLevel);
                if (cloudAmt > 0.01)
                {
                    float cWave = sin(lon * 5.0 + _TimeSec * 0.04 + sin(lat * 7.0) * 1.4) *
                                  cos(lat * 9.0 - lon * 3.0 + _TimeSec * 0.025);
                    float cMask = smoothstep(0.32, 0.82, cWave * 0.5 + 0.5) * cloudAmt * 0.34;
                    surfCol = lerp(surfCol, float3(0.92, 0.96, 1.0), cMask);
                }

                // 3D Orbital Sun Lighting + Mars Sunset Terminator
                float ndotl = dot(finalNormal, sunDir);
                float day = smoothstep(-0.14, 0.18, ndotl);
                float diffuse = max(0.0, ndotl);
                float twilight = exp(-pow((ndotl + 0.02) * 5.2, 2.0));
                float3 sunLight = lerp(float3(0.14, 0.17, 0.25), float3(1.12, 1.04, 0.96), day * (0.25 + 0.75 * diffuse));
                sunLight += lerp(float3(0.38, 0.14, 0.05), float3(0.28, 0.20, 0.14), saturate(_AirLevel)) * twilight * 0.75;

                float3 litCol = surfCol * sunLight;

                // Ocean specular glint
                if (oceanMask > 0.01)
                {
                    float3 halfVec = normalize(sunDir - rd);
                    float spec = pow(max(0.0, dot(finalNormal, halfVec)), 42.0) * oceanMask * day;
                    litCol += float3(0.75, 0.88, 1.0) * spec * 0.55;
                }

                // Colony city lights (warm amber glow around founded sectors, brightest on twilight/night side)
                float cityGlow =
                    cityCluster(pLocal, _CityPos0) +
                    cityCluster(pLocal, _CityPos1) +
                    cityCluster(pLocal, _CityPos2) +
                    cityCluster(pLocal, _CityPos3) +
                    cityCluster(pLocal, _CityPos4) +
                    cityCluster(pLocal, _CityPos5);
                float nightBoost = lerp(1.0, 0.28, day);
                litCol += float3(1.0, 0.74, 0.30) * saturate(cityGlow) * nightBoost * 0.85;

                // Subtle XCOM 2 Geoscape tactical lat/lon graticule (every 30 degrees)
                float lonDeg = lon * 57.29578;
                float latDeg = lat * 57.29578;
                float gLon = abs(frac(lonDeg / 30.0 + 0.5) - 0.5) * 30.0 * max(0.25, cos(lat));
                float gLat = abs(frac(latDeg / 30.0 + 0.5) - 0.5) * 30.0;
                float gridLine = max(smoothstep(0.65, 0.15, gLon), smoothstep(0.65, 0.15, gLat));
                float eqLine = smoothstep(0.95, 0.2, abs(latDeg));
                float3 gridCol = lerp(float3(0.30, 0.75, 1.0), float3(1.0, 0.78, 0.32), eqLine);
                litCol = lerp(litCol, gridCol, gridLine * (0.09 + 0.08 * eqLine));

                // Inner atmospheric Fresnel limb scatter (+ Age I warm amber CO2 sublimation haze)
                float fresnel = pow(1.0 - max(0.0, dot(nView, -rd)), 3.1);
                float rimSun = 0.32 + 0.68 * smoothstep(-0.25, 0.55, dot(nView, sunDir));
                float hazeBoost = saturate(_AmberHazeLevel) * 0.38;
                litCol += atmColor * fresnel * lerp(0.55 + hazeBoost, 0.95, saturate(_AirLevel)) * rimSun;
                if (_AmberHazeLevel > 0.005)
                {
                    float hazeVeil = saturate(_AmberHazeLevel) * (0.08 + 0.14 * fresnel) * day;
                    litCol = lerp(litCol, float3(0.96, 0.68, 0.36), hazeVeil);
                }

                // Anti-aliased outer sphere edge blending smoothly into outer halo
                float edgeAA = smoothstep(0.0, 0.035, sqrt(max(0.0, disc)));
                float3 edgeCol = bg + atmColor * lerp(0.45, 0.85, saturate(_AirLevel)) * rimSun;
                float3 finalCol = lerp(edgeCol, litCol, edgeAA);

                return fixed4(finalCol, 1.0) * i.color;
            }
            ENDCG
        }
    }
}
