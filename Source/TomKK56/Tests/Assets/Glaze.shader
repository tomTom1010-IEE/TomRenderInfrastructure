Shader "Hidden/KK56Test/Glaze" {
    Properties { _Color ("Tint",Color) = (1,1,1,1) }
    SubShader {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Pass {
            Name "ForwardBase"
            Tags { "LightMode"="ForwardBase" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            CGPROGRAM
            #pragma target 4.0
            #pragma only_renderers d3d11
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _Color;
            struct app { float4 vertex:POSITION; float4 color:COLOR; };
            struct vary { float4 vertex:SV_POSITION; float4 color:COLOR; };
            vary vert(app v) {
                vary o;
                o.vertex=UnityObjectToClipPos(v.vertex);
                o.color=v.color;
                return o;
            }
            float4 frag(vary i):SV_Target{return _Color*i.color;}
            ENDCG
        }
    }
}
