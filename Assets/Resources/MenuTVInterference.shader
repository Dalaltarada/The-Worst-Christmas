Shader "The Worst Christmas/Menu TV Interference"
{
    Properties { [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Off ZWrite Off ZTest LEqual
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex:POSITION; float2 uv:TEXCOORD0; };
            struct v2f { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; };
            v2f vert(appdata v) { v2f o; o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.uv; return o; }
            float hash(float2 p) { return frac(sin(dot(p,float2(12.9898,78.233)))*43758.5453); }
            fixed4 frag(v2f i):SV_Target
            {
                float time=_Time.y;
                float noise=hash(floor(i.uv*float2(720,540))+floor(time*18));
                float scan=pow(.5+.5*sin(i.uv.y*540*3.14159),6)*.13;
                float burst=step(.91,hash(float2(floor(time*2),19)));
                float band=1-smoothstep(.004,.018,abs(i.uv.y-frac(time*.37)));
                float vignette=smoothstep(.5,.99,length((i.uv-.5)*1.5))*.3;
                float alpha=scan+vignette+noise*.035+band*burst*.23;
                return fixed4(lerp(float3(0,0,0),float3(.48,.12,.13),band*burst),alpha);
            }
            ENDCG
        }
    }
}
