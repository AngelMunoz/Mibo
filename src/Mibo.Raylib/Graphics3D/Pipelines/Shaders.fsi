namespace Mibo.Elmish.Graphics3D.Pipelines

open Raylib_cs

/// <summary>
/// Built-in GLSL shader generators for the Forward PBR pipeline.
/// </summary>
/// <remarks>
/// Fragment shaders use uniform arrays for point lights. The array size is
/// determined at pipeline creation time (default 8) because GLSL requires
/// compile-time constants for array declarations.
/// </remarks>
module Shaders =
  val forwardVertex: string
  /// <summary>
  /// Instanced variant of the forward vertex shader.
  /// Uses <c>in mat4 instanceTransform</c> (vertex attribute) instead of
  /// <c>uniform mat4 matModel</c>. The <c>mvp</c> uniform must be
  /// view-projection only (without model) — the per-instance model
  /// transform comes from the <c>instanceTransform</c> attribute.
  /// </summary>
  val forwardVertexInstanced: string
  val depthShadowVertex: string
  /// <summary>
  /// Instanced variant of the depth-only shadow pass vertex shader.
  /// Uses <c>in mat4 instanceTransform</c> (vertex attribute) instead of
  /// <c>uniform mat4 matModel</c>. The <c>mvp</c> uniform is view-projection
  /// only (raylib uploads it as such for instanced draws, since no per-instance
  /// model is pushed onto the matrix stack), so the per-instance world position
  /// comes entirely from <c>instanceTransform</c>. Declaring the attribute is
  /// what makes raylib resolve <c>SHADER_LOC_VERTEX_INSTANCETRANSFORM</c> and
  /// wire up the instance transform VBO — without it, every instance collapses
  /// to a single clip-space position.
  /// </summary>
  val depthShadowVertexInstanced: string
  val depthShadowFragment: string
  val forwardVertexSkinned: string
  /// <summary>
  /// Skinned + instanced variant of the forward vertex shader — a merge of
  /// <c>forwardVertexInstanced</c> and <c>forwardVertexSkinned</c>. Per-instance
  /// model transforms come from the <c>instanceTransform</c> attribute (declaring
  /// it makes raylib wire the instance VBO) and the <c>mvp</c> uniform is
  /// view-projection only. Bone matrices come from the <c>bonePalette</c> texture
  /// instead of the <c>boneMatrices[128]</c> uniform array: the texture stores
  /// the same raw bytes the uniform path hands to <c>glUniformMatrix4fv</c>
  /// (transpose=GL_FALSE), so texel <c>(boneIndex*4+c, instance)</c> holds
  /// column <c>c</c> of the instance's bone matrix. <c>gl_InstanceID</c> indexes
  /// the instance row. <c>bonePaletteSize</c> is <c>(boneCount*4, instanceCount)</c>
  /// — declared for user shaders that want bounds checks; the built-in path
  /// keeps indices in range by construction.
  /// </summary>
  val forwardVertexSkinnedInstanced: string
  val depthShadowVertexSkinned: string
  /// <summary>
  /// Skinned + instanced variant of the depth-only shadow pass vertex shader —
  /// <c>depthShadowVertexSkinned</c> with the bone palette read from the
  /// <c>bonePalette</c> texture (same layout as
  /// <c>forwardVertexSkinnedInstanced</c>) and the per-instance world transform
  /// from the <c>instanceTransform</c> attribute. <c>mvp</c> is view-projection
  /// only, like <c>depthShadowVertexInstanced</c>.
  /// </summary>
  val depthShadowVertexSkinnedInstanced: string
  val postProcessVertex: string
  val postProcessFragment: string

  val forwardFragmentFmt:
    maxPointLights: int -> maxSpotLights: int -> maxShadowCasters: int -> string

  /// <summary>
  /// Loads the built-in forward PBR vertex + fragment shader.
  /// The fragment shader is generated with the specified light and shadow array sizes.
  /// </summary>
  val loadForwardShader:
    maxPointLights: int -> maxSpotLights: int -> maxShadowCasters: int -> Shader

  /// <summary>
  /// Loads the instanced forward PBR vertex + fragment shader.
  /// Uses <c>in mat4 instanceTransform</c> for per-instance model transforms.
  /// The <c>mvp</c> uniform must be view-projection only (without model).
  /// </summary>
  val loadForwardInstancedShader:
    maxPointLights: int -> maxSpotLights: int -> maxShadowCasters: int -> Shader

  /// <summary>Loads the depth-only shadow pass vertex + fragment shader (C example compatible).</summary>
  val loadDepthShadowShader: unit -> Shader
  /// <summary>
  /// Loads the instanced depth-only shadow pass vertex + fragment shader.
  /// Used for <c>DrawMeshInstanced</c> casters so per-instance transforms reach
  /// the depth shader via the <c>instanceTransform</c> attribute.
  /// </summary>
  val loadDepthShadowInstancedShader: unit -> Shader

  /// <summary>Loads the skinned forward PBR vertex + fragment shader.</summary>
  /// <remarks>
  /// Uses <c>vertexBoneIndices</c> and <c>vertexBoneWeights</c> vertex attributes plus
  /// a <c>boneMatrices[128]</c> uniform array for GPU skeletal animation.
  /// Raylib binds these attribute/uniform names automatically during shader linking.
  /// </remarks>
  val loadForwardSkinnedShader:
    maxPointLights: int -> maxSpotLights: int -> maxShadowCasters: int -> Shader

  /// <summary>Loads the skinned depth-only shadow pass vertex + fragment shader.</summary>
  val loadDepthShadowSkinnedShader: unit -> Shader

  /// <summary>Loads the skinned + instanced forward PBR vertex + fragment shader.</summary>
  /// <remarks>
  /// Per-instance transforms come from the <c>instanceTransform</c> attribute and
  /// per-instance bone palettes from the <c>bonePalette</c> texture — see
  /// <c>forwardVertexSkinnedInstanced</c>. The <c>mvp</c> uniform must be
  /// view-projection only (without model).
  /// </remarks>
  val loadForwardSkinnedInstancedShader:
    maxPointLights: int -> maxSpotLights: int -> maxShadowCasters: int -> Shader

  /// <summary>Loads the skinned + instanced depth-only shadow pass vertex + fragment shader.</summary>
  val loadDepthShadowSkinnedInstancedShader: unit -> Shader
  /// <summary>Loads the built-in fullscreen post-process vertex + fragment shader.</summary>
  val loadPostProcessShader: unit -> Shader
