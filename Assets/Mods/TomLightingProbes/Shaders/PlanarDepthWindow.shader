Shader "Hidden/TomPlanar/DepthWindow" {
    SubShader {
        Pass {
            Cull Off ZTest Always ZWrite On ColorMask 0
            CGPROGRAM
            #pragma only_renderers d3d11
            #pragma target 5.0
            #pragma vertex vert
            #pragma fragment frag
            Texture2D<float> _WindowDepth;
            float _WindowOffset;
            float4 vert(uint id : SV_VertexID) : SV_POSITION {
                return float4(float2((id<<1)&2,id&2)*2-1,0,1);
            }
            float frag(float4 p : SV_POSITION) : SV_Depth {
                return _WindowDepth.Load(int3((int)p.x+(int)_WindowOffset,(int)p.y,0));
            }
            ENDCG
        }
    }
    Fallback Off
}
