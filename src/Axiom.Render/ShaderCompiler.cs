using System.Text;
using SDL;
using Vortice.Dxc;

namespace Axiom.Render;

/// <summary>Compiles the embedded HLSL files to the format the GPU backend wants.</summary>
internal static class ShaderCompiler
{
    /// <summary>Files are joined in order, so a later one can use what an earlier one defines.</summary>
    public static byte[] Compile(DxcShaderStage stage, string entry, SDL_GPUShaderFormat format, params string[] files)
    {
        var source = new StringBuilder();
        foreach (string file in files)
        {
            using var stream = typeof(ShaderCompiler).Assembly.GetManifestResourceStream(file)
                ?? throw new FileNotFoundException($"shader '{file}' is not embedded");
            source.AppendLine($"#line 1 \"{file}\"").AppendLine(new StreamReader(stream).ReadToEnd());
        }
        var options = new DxcCompilerOptions
        {
            ShaderModel = DxcShaderModel.Model6_0,
            GenerateSpirv = format == SDL_GPUShaderFormat.SDL_GPU_SHADERFORMAT_SPIRV,
        };
        using var result = DxcCompiler.Compile(stage, source.ToString(), entry, options, files[^1], null, null, null);
        if (result.GetStatus().Failure) throw new InvalidOperationException($"shader {entry}: {result.GetErrors()}");
        return result.GetObjectBytecodeArray();
    }
}
