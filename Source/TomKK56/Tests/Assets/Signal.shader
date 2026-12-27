Shader "Hidden/KK56Test/Signal" {
    Properties { _Color ("Color",Color) = (1,0,0,1) }
    SubShader {
        Tags { "RenderType"="Opaque" }
        Pass {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma target 4.0
            #pragma only_renderers d3d11
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _Color;
            float4 vert(float4 p:POSITION):SV_POSITION {return UnityObjectToClipPos(p);}
            float4 frag():SV_Target{return _Color;}
            ENDCG
        }
        UsePass "Legacy Shaders/VertexLit/SHADOWCASTER"
    }
}
