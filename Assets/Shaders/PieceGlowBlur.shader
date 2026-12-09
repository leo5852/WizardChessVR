// 기물 발광 맵 번짐: 원래 마스크는 그대로 두고, 흐린 마스크를 바깥으로 겹친다 (PieceGlow에서 사용)
Shader "Hidden/WizardChess/PieceGlowBlur"
{
    Properties
    {
        _MainTex ("Source", 2D) = "black" {}
        _BlurTex ("Blurred", 2D) = "black" {}
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always

        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _MainTex;
        float4 _MainTex_TexelSize;
        sampler2D _BlurTex;
        float2 _Dir;        // 한 탭 간격 (텍셀 단위, 가로 또는 세로)
        float _Strength;    // 번진 빛 세기

        struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

        v2f vert (appdata_img v)
        {
            v2f o;
            o.pos = UnityObjectToClipPos(v.vertex);
            o.uv = v.texcoord;
            return o;
        }

        // 9탭 가우시안 (한 방향)
        float4 fragBlur (v2f i) : SV_Target
        {
            const float w0 = 0.2270270270, w1 = 0.1945945946, w2 = 0.1216216216, w3 = 0.0540540541, w4 = 0.0162162162;
            float2 d = _Dir * _MainTex_TexelSize.xy;
            float4 c = tex2D(_MainTex, i.uv) * w0;
            c += (tex2D(_MainTex, i.uv + d) + tex2D(_MainTex, i.uv - d)) * w1;
            c += (tex2D(_MainTex, i.uv + d * 2) + tex2D(_MainTex, i.uv - d * 2)) * w2;
            c += (tex2D(_MainTex, i.uv + d * 3) + tex2D(_MainTex, i.uv - d * 3)) * w3;
            c += (tex2D(_MainTex, i.uv + d * 4) + tex2D(_MainTex, i.uv - d * 4)) * w4;
            return c;
        }

        // 원래 마스크는 그대로, 바깥은 흐린 마스크
        float4 fragCombine (v2f i) : SV_Target
        {
            float4 src = tex2D(_MainTex, i.uv);
            float4 halo = saturate(tex2D(_BlurTex, i.uv) * _Strength);
            return max(src, halo);
        }
        ENDCG

        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragBlur
        ENDCG }

        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragCombine
        ENDCG }
    }
}
