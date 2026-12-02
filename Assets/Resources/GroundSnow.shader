Shader "The Worst Christmas/Ground Snow"
{
    Properties { _Color ("Snow colour", Color) = (.92,.95,1,1) }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        CGPROGRAM
        #pragma surface surf Lambert alpha:fade
        fixed4 _Color;
        struct Input { float3 worldPos; float4 color : COLOR; };
        float hash(float2 p)
        {
            return frac(sin(dot(p, float2(12.9898,78.233))) * 43758.5453);
        }
        float noise(float2 p)
        {
            float2 cell = floor(p), f = frac(p);
            f = f * f * (3 - 2 * f);
            return lerp(lerp(hash(cell), hash(cell + float2(1,0)), f.x),
                lerp(hash(cell + float2(0,1)), hash(cell + 1), f.x), f.y);
        }
        void surf(Input IN, inout SurfaceOutput o)
        {
            float drift = noise(IN.worldPos.xz * 1.8);
            float grain = noise(IN.worldPos.xz * 35);
            o.Albedo = _Color.rgb * lerp(.86, 1, drift) * lerp(.97, 1, grain);
            // A little underlying ground detail remains visible, with uneven,
            // feathered edges instead of hard white slabs or glowing patches.
            o.Alpha = smoothstep(.05, .9, IN.color.a - (1 - drift) * .22)
                * lerp(.88, .98, drift);
        }
        ENDCG
    }
    Fallback "Diffuse"
}
