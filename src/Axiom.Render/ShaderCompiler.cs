using System.Security.Cryptography;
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
        // Compiling takes seconds, so results are kept next to the program, by a hash of everything they depend on.
        string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{stage} {entry} {format} {typeof(DxcCompiler).Assembly.GetName().Version}\n{source}")))[..32];
        string kept = Path.Combine(AppContext.BaseDirectory, "shader-cache", $"{entry}-{key}.bin");
        if (File.Exists(kept)) return File.ReadAllBytes(kept);
        var code = Compile(stage, entry, format, files, source.ToString());
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(kept)!);
            foreach (string old in Directory.GetFiles(Path.GetDirectoryName(kept)!, entry + "-*.bin")) File.Delete(old);
            // Another copy of the program may be reading or writing the same one.
            string fresh = $"{kept}.{Environment.ProcessId}";
            File.WriteAllBytes(fresh, code);
            File.Move(fresh, kept, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // then it is compiled again next time
        return code;
    }

    private static byte[] Compile(DxcShaderStage stage, string entry, SDL_GPUShaderFormat format, string[] files, string source)
    {
        var options = new DxcCompilerOptions
        {
            ShaderModel = DxcShaderModel.Model6_0,
            GenerateSpirv = format == SDL_GPUShaderFormat.SDL_GPU_SHADERFORMAT_SPIRV,
        };
        using var result = DxcCompiler.Compile(stage, source, entry, options, files[^1],
            [new() { Name = stage == DxcShaderStage.Vertex ? "VERTEX" : "FRAGMENT", Value = "1" }], null, null);
        if (result.GetStatus().Failure) throw new InvalidOperationException($"shader {entry}: {result.GetErrors()}");
        return result.GetObjectBytecodeArray();
    }

    /// <summary>Compiles a shader and hands it to the graphics card.</summary>
    public static unsafe SDL_GPUShader* Create(GpuDevice device, DxcShaderStage stage, string entry, string[] files, uint uniforms, uint textures, uint storage)
    {
        byte[] code = Compile(stage, entry, device.ShaderFormat, files);
        fixed (byte* codePointer = code, entryPointer = Encoding.UTF8.GetBytes(entry + "\0"))
        {
            var info = new SDL_GPUShaderCreateInfo
            {
                code = codePointer,
                code_size = (nuint)code.Length,
                entrypoint = entryPointer,
                format = device.ShaderFormat,
                stage = stage == DxcShaderStage.Vertex
                    ? SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_VERTEX : SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_FRAGMENT,
                num_uniform_buffers = uniforms,
                num_samplers = textures,
                num_storage_buffers = storage,
            };
            var shader = SDL3.SDL_CreateGPUShader(device.Handle, &info);
            GpuDevice.Check(shader != null);
            return shader;
        }
    }
}
