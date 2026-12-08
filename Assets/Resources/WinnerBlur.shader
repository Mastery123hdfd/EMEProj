Shader "Hidden/Cty/WinnerBlur"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float4 _BlurDirection;

            fixed4 frag(v2f_img input) : SV_Target
            {
                float2 stepSize = _BlurDirection.xy * 2.5;
                fixed4 color = tex2D(_MainTex, input.uv) * 0.227027;
                color += tex2D(_MainTex, input.uv + stepSize * 1.0) * 0.1945946;
                color += tex2D(_MainTex, input.uv - stepSize * 1.0) * 0.1945946;
                color += tex2D(_MainTex, input.uv + stepSize * 2.0) * 0.1216216;
                color += tex2D(_MainTex, input.uv - stepSize * 2.0) * 0.1216216;
                color += tex2D(_MainTex, input.uv + stepSize * 3.0) * 0.054054;
                color += tex2D(_MainTex, input.uv - stepSize * 3.0) * 0.054054;
                color += tex2D(_MainTex, input.uv + stepSize * 4.0) * 0.016216;
                color += tex2D(_MainTex, input.uv - stepSize * 4.0) * 0.016216;
                return color;
            }
            ENDCG
        }
    }
}
