Shader "The Worst Christmas/Ground Snow"
{
    Properties { _Color ("Snow colour", Color) = (.92,.95,1,1) }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Lambert
        fixed4 _Color;
        struct Input { float3 worldPos; };
        void surf(Input IN, inout SurfaceOutput o)
        {
            float grain = frac(sin(dot(floor(IN.worldPos.xz * 60), float2(12.9898,78.233))) * 43758.5453);
            o.Albedo = _Color.rgb * lerp(.92, 1, grain);
            o.Emission = _Color.rgb * .08;
            o.Alpha = 1;
        }
        ENDCG
    }
    Fallback "Diffuse"
}
