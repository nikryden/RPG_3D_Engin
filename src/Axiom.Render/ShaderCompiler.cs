using SDL;
using Vortice.Dxc;

namespace Axiom.Render;

/// <summary>Compiles the embedded HLSL files to the format the GPU backend wants.</summary>
internal static class ShaderCompiler
{
    public static byte[] Compile(string file, DxcShaderStage stage, string entry, SDL_GPUShaderFormat format)
    {
        using var stream = typeof(ShaderCompiler).Assembly.GetManifestResourceStream(file)
            ?? throw new FileNotFoundException($"shader '{file}' is not embedded");
        string source = new StreamReader(stream).ReadToEnd();
        var options = new DxcCompilerOptions
        {
            ShaderModel = DxcShaderModel.Model6_0,
            GenerateSpirv = format == SDL_GPUShaderFormat.SDL_GPU_SHADERFORMAT_SPIRV,
        };
        DxcDefine[] defines = [new() { Name = stage == DxcShaderStage.Vertex ? "VERTEX" : "FRAGMENT", Value = "1" }];
        using var result = DxcCompiler.Compile(stage, source, entry, options, file, defines, null, null);
        if (result.GetStatus().Failure) throw new InvalidOperationException($"shader {file}: {result.GetErrors()}");
        return result.GetObjectBytecodeArray();
    }
}
