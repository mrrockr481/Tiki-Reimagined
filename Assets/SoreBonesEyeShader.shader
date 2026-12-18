// URP 12.1 (Unity 2021.3.x) compatible, fully self-contained eye shader.
// No external .hlsl files are needed (the old version included
// Assets/Shader/SoreBonesEyeShaderInput.hlsl / ...ForwardPass.hlsl, which did not exist,
// and URP 17-only headers such as FoveatedRenderingKeywords.hlsl / RenderingLayers.hlsl).
//
// Requires: Universal Render Pipeline package 12.1.x (default for Unity 2021.3), forward rendering.
Shader "SoreBones/EyeShader"
{
	Properties
	{
		_PupilSize ("Pupil Size", Float) = 0.05
		_ColorPupilSize ("Color Pupil Size", Float) = -0.24
		_EyeEdgeSharpness ("Eye Edge Sharpness", Float) = 0.5
		_MainColor ("Main Color", Color) = (1,1,1,1)
		_PupilColorPrimary ("Pupil Color Primary", Color) = (0.5,0.73,0.77,1)
		_PupilColorSecondary ("Pupil Color Secondary", Color) = (0,0,0,1)
		_Smoothness ("Smoothness", Range(0, 1)) = 0.5
		_FrenselOutlinePower ("Fresnel Outline Power", Float) = 1
		_FrenselOutlineColor ("Fresnel Outline Color", Color) = (0.7,0.7,0.7,1)
		_FrenselOutlineMultiplier ("Fresnel Outline Multiplier", Float) = 1
		_Glow ("Glow", Float) = 0
		_ViewAngleShift ("View Angle Pupil Shift", Float) = 0.15
		_LimbDarkening ("Dark Limb Strength", Range(0, 1)) = 0.5
	}

	SubShader
	{
		Tags
		{
			"RenderType" = "Opaque"
			"RenderPipeline" = "UniversalPipeline"
			"UniversalMaterialType" = "Lit"
			"Queue" = "Geometry"
			"IgnoreProjector" = "True"
		}
		LOD 300

		HLSLINCLUDE
		#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
		#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"

		// Same CBUFFER for every pass => SRP Batcher friendly (except the UsePass DepthNormals)
		CBUFFER_START(UnityPerMaterial)
			float _PupilSize;
			float _ColorPupilSize;
			float _EyeEdgeSharpness;
			half4 _MainColor;
			half4 _PupilColorPrimary;
			half4 _PupilColorSecondary;
			half _Smoothness;
			float _FrenselOutlinePower;
			half4 _FrenselOutlineColor;
			float _FrenselOutlineMultiplier;
			float _Glow;
			float _ViewAngleShift;
			half _LimbDarkening;
		CBUFFER_END
		ENDHLSL

		// ------------------------------------------------------------------
		Pass
		{
			Name "ForwardLit"
			Tags { "LightMode" = "UniversalForward" }

			HLSLPROGRAM
			#pragma target 3.5

			#pragma vertex EyePassVertex
			#pragma fragment EyePassFragment

			// Universal Pipeline keywords (all exist in URP 12.1)
			#pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
			#pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
			#pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
			#pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
			#pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
			#pragma multi_compile_fragment _ _SHADOWS_SOFT
			#pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
			#pragma multi_compile_fragment _ _LIGHT_COOKIES
			#pragma multi_compile _ _LIGHT_LAYERS

			// Unity defined keywords
			#pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
			#pragma multi_compile _ SHADOWS_SHADOWMASK
			#pragma multi_compile _ DIRLIGHTMAP_COMBINED
			#pragma multi_compile _ LIGHTMAP_ON
			#pragma multi_compile_fog
			#pragma multi_compile_instancing

			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceData.hlsl"
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

			struct Attributes
			{
				float4 positionOS : POSITION;
				float3 normalOS   : NORMAL;
				float4 tangentOS  : TANGENT;
				float2 uv         : TEXCOORD0;
				float2 lightmapUV : TEXCOORD1;
				UNITY_VERTEX_INPUT_INSTANCE_ID
			};

			struct Varyings
			{
				float4 positionCS : SV_POSITION;
				float2 uv         : TEXCOORD0;
				float3 positionWS : TEXCOORD1;
				float3 normalWS   : TEXCOORD2;
				float3 viewDirTS  : TEXCOORD3;
				half4  fogFactorAndVertexLight : TEXCOORD4; // x: fog, yzw: vertex lights
				DECLARE_LIGHTMAP_OR_SH(lightmapUV, vertexSH, 5);
				UNITY_VERTEX_INPUT_INSTANCE_ID
				UNITY_VERTEX_OUTPUT_STEREO
			};

			Varyings EyePassVertex(Attributes input)
			{
				Varyings output = (Varyings)0;
				UNITY_SETUP_INSTANCE_ID(input);
				UNITY_TRANSFER_INSTANCE_ID(input, output);
				UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

				VertexPositionInputs vertexInput = GetVertexPositionInputs(input.positionOS.xyz);
				VertexNormalInputs normalInput = GetVertexNormalInputs(input.normalOS, input.tangentOS);

				float3 viewDirWS = GetWorldSpaceViewDir(vertexInput.positionWS);
				float3x3 tbn = float3x3(normalInput.tangentWS, normalInput.bitangentWS, normalInput.normalWS);

				output.positionCS = vertexInput.positionCS;
				output.positionWS = vertexInput.positionWS;
				output.normalWS = normalInput.normalWS;
				output.viewDirTS = mul(tbn, viewDirWS);
				output.uv = input.uv;

				half3 vertexLight = VertexLighting(vertexInput.positionWS, normalInput.normalWS);
				half fogFactor = ComputeFogFactor(vertexInput.positionCS.z);
				output.fogFactorAndVertexLight = half4(fogFactor, vertexLight);

				OUTPUT_LIGHTMAP_UV(input.lightmapUV, unity_LightmapST, output.lightmapUV);
				OUTPUT_SH(output.normalWS.xyz, output.vertexSH);
				return output;
			}

			half4 EyePassFragment(Varyings input) : SV_Target
			{
				UNITY_SETUP_INSTANCE_ID(input);
				UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

				float3 normalWS = normalize(input.normalWS);
				float3 viewDirWS = SafeNormalize(GetCameraPositionWS() - input.positionWS);

				// --- Eye pattern: pupil follows the view angle ---------------------
				float3 vts = normalize(input.viewDirTS);
				float2 shift = vts.xy / max(vts.z, 0.2) * _ViewAngleShift; // flip sign of _ViewAngleShift if it moves the wrong way
				float2 centered = input.uv - 0.5;
				float r = length(centered - shift) * 2.0;
				float rLimb = length(centered) * 2.0;

				float soft = (1.0 - saturate(_EyeEdgeSharpness)) * 0.25 + 0.001;
				float pupilRadius = 0.2 + _PupilSize;
				float colorRadius = 0.6 + _ColorPupilSize;
				float colorMask = smoothstep(colorRadius + soft, colorRadius - soft, r);
				float pupilMask = smoothstep(pupilRadius + soft, pupilRadius - soft, r);

				half3 albedo = lerp(_MainColor.rgb, _PupilColorPrimary.rgb, colorMask);
				albedo = lerp(albedo, _PupilColorSecondary.rgb, pupilMask);

				// Dark limb (darkens towards the edge of the eyeball UV disc)
				float limb = saturate((rLimb - 0.7) / 0.3);
				albedo *= 1.0 - limb * _LimbDarkening;

				// Fresnel outline + glow (added as emission)
				float fres = pow(1.0 - saturate(dot(normalWS, viewDirWS)), max(_FrenselOutlinePower, 0.0001));
				half3 emission = _FrenselOutlineColor.rgb * (fres * _FrenselOutlineMultiplier);
				emission += albedo * _Glow;

				// --- Lighting ------------------------------------------------------
				SurfaceData surfaceData = (SurfaceData)0;
				surfaceData.albedo = albedo;
				surfaceData.metallic = 0;
				surfaceData.specular = half3(0, 0, 0);
				surfaceData.smoothness = _Smoothness;
				surfaceData.occlusion = 1;
				surfaceData.emission = emission;
				surfaceData.alpha = 1;
				surfaceData.normalTS = half3(0, 0, 1);

				InputData inputData = (InputData)0;
				inputData.positionWS = input.positionWS;
				inputData.normalWS = normalWS;
				inputData.viewDirectionWS = viewDirWS;
				inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
				inputData.fogCoord = input.fogFactorAndVertexLight.x;
				inputData.vertexLighting = input.fogFactorAndVertexLight.yzw;
				inputData.bakedGI = SAMPLE_GI(input.lightmapUV, input.vertexSH, inputData.normalWS);
				inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
				inputData.shadowMask = SAMPLE_SHADOWMASK(input.lightmapUV);

				half4 color = UniversalFragmentPBR(inputData, surfaceData);
				color.rgb = MixFog(color.rgb, inputData.fogCoord);
				color.a = 1;
				return color;
			}
			ENDHLSL
		}

		// ------------------------------------------------------------------
		Pass
		{
			Name "ShadowCaster"
			Tags { "LightMode" = "ShadowCaster" }

			ZWrite On
			ZTest LEqual
			ColorMask 0

			HLSLPROGRAM
			#pragma target 3.5
			#pragma vertex ShadowPassVertex
			#pragma fragment ShadowPassFragment

			#pragma multi_compile_instancing
			#pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

			float3 _LightDirection;
			float3 _LightPosition;

			struct Attributes
			{
				float4 positionOS : POSITION;
				float3 normalOS   : NORMAL;
				UNITY_VERTEX_INPUT_INSTANCE_ID
			};

			struct Varyings
			{
				float4 positionCS : SV_POSITION;
			};

			Varyings ShadowPassVertex(Attributes input)
			{
				Varyings output;
				UNITY_SETUP_INSTANCE_ID(input);

				float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
				float3 normalWS = TransformObjectToWorldNormal(input.normalOS);

			#if _CASTING_PUNCTUAL_LIGHT_SHADOW
				float3 lightDirectionWS = normalize(_LightPosition - positionWS);
			#else
				float3 lightDirectionWS = _LightDirection;
			#endif

				float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
			#if UNITY_REVERSED_Z
				positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
			#else
				positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
			#endif
				output.positionCS = positionCS;
				return output;
			}

			half4 ShadowPassFragment(Varyings input) : SV_TARGET
			{
				return 0;
			}
			ENDHLSL
		}

		// ------------------------------------------------------------------
		Pass
		{
			Name "DepthOnly"
			Tags { "LightMode" = "DepthOnly" }

			ZWrite On
			ColorMask 0

			HLSLPROGRAM
			#pragma target 3.5
			#pragma vertex DepthVertex
			#pragma fragment DepthFragment
			#pragma multi_compile_instancing

			struct Attributes
			{
				float4 positionOS : POSITION;
				UNITY_VERTEX_INPUT_INSTANCE_ID
			};

			struct Varyings
			{
				float4 positionCS : SV_POSITION;
				UNITY_VERTEX_INPUT_INSTANCE_ID
				UNITY_VERTEX_OUTPUT_STEREO
			};

			Varyings DepthVertex(Attributes input)
			{
				Varyings output = (Varyings)0;
				UNITY_SETUP_INSTANCE_ID(input);
				UNITY_TRANSFER_INSTANCE_ID(input, output);
				UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
				output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
				return output;
			}

			half4 DepthFragment(Varyings input) : SV_TARGET
			{
				return 0;
			}
			ENDHLSL
		}

		// Depth-normals prepass (used by SSAO "Depth Normals" source etc.) - borrowed from URP/Lit
		// so the normal encoding always matches the installed URP version.
		UsePass "Universal Render Pipeline/Lit/DEPTHNORMALS"
	}

	Fallback "Hidden/Universal Render Pipeline/FallbackError"
}
