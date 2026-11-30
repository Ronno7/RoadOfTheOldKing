// Trees bending in the wind (user, 18 Nov: "an RPG world should feel alive"; #99; 29 Nov: whole-pixel moves read as
// "chunks of a tree jittering around", so the motion is smooth). URP's Sprite-Lit-Default with two additions:
//  - the vertex widens the sprite's quad sideways by _Pad pixels, so a leaning crown is never cut off, and finds the
//    tree's root, so every tree has its own phase;
//  - the fragment shifts each pixel row of the crown sideways by a continuous amount: none at the crown's base, the most
//    at its top. Rows move as whole strips at screen resolution (the camera isn't pixel perfect), so the art keeps its
//    pixels while the crown sways smoothly.
// The breeze is the grass's own (InteractiveVegetation): one wave travelling east across the map, so a gust that crosses
// the grass carries on through the trees. A slow swell travels the same way; the top trails the middle, so the bend
// flows up the crown; a faint ripple runs up through the leaves. Trunk, depth, collision and baked shadow never move.
Shader "RoadOfTheOldKing/TreeWind"
{
    Properties
    {
        _MainTex("Diffuse", 2D) = "white" {}
        _MaskTex("Mask", 2D) = "white" {}
        _NormalMap("Normal Map", 2D) = "bump" {}
        [MaterialToggle] _ZWrite("ZWrite", Float) = 0

        _SpriteRect("Sprite in its texture, pixels (x, y from bottom-left, width, height)", Vector) = (0, 0, 46, 61)
        _TextureTexels("Texture size in pixels (width, height)", Vector) = (46, 61, 0, 0)
        _CrownBase("Crown base (0 bottom of sprite, 1 top)", Range(0, 1)) = 0.28
        _Sway("Sway at the top of the crown (pixels)", Range(0, 4)) = 1.1
        _Lag("Top of the crown trailing its middle (radians)", Range(0, 3)) = 0.9
        _Ripple("Ripple up through the leaves (pixels)", Range(0, 1)) = 0.2
        _Pad("Room each side for the lean (pixels)", Range(0, 8)) = 3

        // Legacy properties. They're here so that materials using this shader can gracefully fallback to the legacy sprite shader.
        [HideInInspector] _Color("Tint", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor("RendererColor", Color) = (1,1,1,1)
        [HideInInspector] _AlphaTex("External Alpha", 2D) = "white" {}
        [HideInInspector] _EnableExternalAlpha("Enable External Alpha", Float) = 0
    }

    SubShader
    {
        Tags {"Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Cull Off
        ZWrite [_ZWrite]

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

        // NOTE: Do not ifdef the properties here as SRP batcher can not handle different layouts.
        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            float4 _SpriteRect, _TextureTexels;
            float _CrownBase, _Sway, _Lag, _Ripple, _Pad;
        CBUFFER_END

        // Reduce motion (FeedbackSettings): 1 calms the sway to a third. A global, so an unset value means full motion.
        float _TreeWindCalm;

        #define WIND_PIXELS_PER_UNIT 16.0

        // Where a texture coordinate falls within the sprite: 0..1 across its own rectangle, which may be one cell of a
        // sheet (the forest edges' whole trees come from Trees16).
        float2 WindLocal(float2 uv)
        {
            return (uv * _TextureTexels.xy - _SpriteRect.xy) / _SpriteRect.zw;
        }

        // Vertex: the tree's root (the same point for all four corners) and its flip, then the quad widened sideways.
        float4 WindVertex(inout float3 positionOS, inout float2 uv, float2 flip)
        {
            float2 local = WindLocal(uv);
            float2 size = _SpriteRect.zw / WIND_PIXELS_PER_UNIT;
            float3 rootOS = positionOS - float3(local.x * size.x * flip.x, local.y * size.y * flip.y, 0);
            float side = local.x < 0.5 ? -1.0 : 1.0;
            positionOS.x += side * flip.x * _Pad / WIND_PIXELS_PER_UNIT;
            uv.x += side * _Pad / _TextureTexels.x;
            float3 rootWS = TransformObjectToWorld(rootOS);
            return float4(rootWS.xy, flip.x, 0);
        }

        // Fragment: where to read this pixel from. Each pixel row of the crown shifts as one strip, by a smooth amount.
        float2 WindUV(float2 uv, float4 wind)
        {
            float row = (floor(WindLocal(uv).y * _SpriteRect.w) + 0.5) / _SpriteRect.w;
            float along = saturate((row - _CrownBase) / max(1e-3, 1.0 - _CrownBase));
            float bend = along * sqrt(along);                      // stiff by the trunk, free at the top
            float2 root = wind.xy;
            float seed = frac(sin(dot(root, float2(12.9898, 78.233))) * 43758.5453);
            float t = _Time.y;
            float breeze = t * 1.55 - root.x * 0.42 - root.y * 0.31 + seed * 0.35;   // InteractiveVegetation's wave
            float swell = 1.0 + 0.45 * sin(t * 0.37 - root.x * 0.11 + 1.7);           // slow gusts, travelling the same way
            float sway = sin(breeze - _Lag * along) + 0.25 * sin(t * 2.7 + seed * 6.2831 - _Lag * along);
            float ripple = sin(t * 3.1 - along * 9.0 + seed * 6.2831);
            // A positive grass rotation leans left, so the crown leans left with it.
            float shift = bend * (_Ripple * ripple - _Sway * swell * sway) * lerp(1.0, 0.33, saturate(_TreeWindCalm)); // pixels, world +x
            uv.x -= shift * wind.z / _TextureTexels.x;                            // a flipped sprite reads the other way
            return uv;
        }

        // Nothing outside the sprite's own rectangle: the widened edges, and a sheet's neighbouring cells.
        void WindClip(float2 uv)
        {
            float2 local = WindLocal(uv);
            clip(min(min(local.x, 1.0 - local.x), min(local.y, 1.0 - local.y)));
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex LitVertex
            #pragma fragment LitFragment

            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightShared.hlsl"

            // GPU Instancing
            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY
            #pragma multi_compile _ SKINNED_SPRITE

            struct Attributes
            {
                COMMON_2D_INPUTS
                half4 color        : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_LIT_OUTPUTS
                half4 color        : COLOR;
                float4 wind        : TEXCOORD4;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Lit2DCommon.hlsl"

            Varyings LitVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);
                float4 wind = WindVertex(input.positionOS, input.uv, unity_SpriteProps.xy);

                Varyings o = CommonLitVertex(input);
                o.color = input.color * _Color * unity_SpriteColor;
                o.wind = wind;
                return o;
            }

            half4 LitFragment(Varyings input) : SV_Target
            {
                input.uv = WindUV(input.uv, input.wind);
                WindClip(input.uv);
                return CommonLitFragment(input, input.color);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "NormalsRendering"}

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex NormalsRenderingVertex
            #pragma fragment NormalsRenderingFragment

            // GPU Instancing
            #pragma multi_compile_instancing
            #pragma multi_compile _ SKINNED_SPRITE

            struct Attributes
            {
                COMMON_2D_NORMALS_INPUTS
                float4 color        : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_NORMALS_OUTPUTS
                half4   color           : COLOR;
                float4  wind            : TEXCOORD4;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Normals2DCommon.hlsl"

            Varyings NormalsRenderingVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);
                float4 wind = WindVertex(input.positionOS, input.uv, unity_SpriteProps.xy);

                Varyings o = CommonNormalsVertex(input);
                o.color = input.color * _Color * unity_SpriteColor;
                o.wind = wind;
                return o;
            }

            half4 NormalsRenderingFragment(Varyings input) : SV_Target
            {
                input.uv = WindUV(input.uv, input.wind);
                WindClip(input.uv);
                return CommonNormalsFragment(input, input.color);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" "Queue"="Transparent" "RenderType"="Transparent"}

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex UnlitVertex
            #pragma fragment UnlitFragment

            struct Attributes
            {
                COMMON_2D_INPUTS
                half4 color : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_OUTPUTS
                half4 color : COLOR;
                float4 wind : TEXCOORD4;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/2DCommon.hlsl"

            // GPU Instancing
            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY SKINNED_SPRITE

            Varyings UnlitVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);
                float4 wind = WindVertex(input.positionOS, input.uv, unity_SpriteProps.xy);

                Varyings o = CommonUnlitVertex(input);
                o.color = input.color *_Color * unity_SpriteColor;
                o.wind = wind;
                return o;
            }

            half4 UnlitFragment(Varyings input) : SV_Target
            {
                input.uv = WindUV(input.uv, input.wind);
                WindClip(input.uv);
                return CommonUnlitFragment(input, input.color);
            }
            ENDHLSL
        }
    }
}
