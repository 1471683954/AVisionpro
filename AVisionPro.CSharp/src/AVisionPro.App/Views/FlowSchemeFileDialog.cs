using System.Text;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using AVisionPro.Core.Settings;

namespace AVisionPro.App.Views;

internal static class FlowSchemeFileDialog
{
  /// <summary>Linux/GTK 对未知扩展名过滤较严，需同时提供 MimeTypes 与宽松 pattern。</summary>
  private static readonly FilePickerFileType AllFilesType = new("所有文件 (*.*)")
  {
    Patterns = ["*"],
    MimeTypes = ["*/*"],
  };

  private static readonly FilePickerFileType JsonFileType = new("JSON (*.json)")
  {
    Patterns = ["*.json", "*.JSON", "*"],
    MimeTypes = ["application/json", "text/plain", "*/*"],
  };

  private static readonly FilePickerFileType SchemeFileType = new($"流程方案 (*{FlowSchemeFile.Extension})")
  {
    Patterns =
    [
      $"*{FlowSchemeFile.Extension}",
      $"*{FlowSchemeFile.Extension.ToUpperInvariant()}",
      "*.json",
      "*.JSON",
      "*",
    ],
    MimeTypes =
    [
      "application/json",
      "text/plain",
      "application/octet-stream",
      "*/*",
    ],
  };

  public sealed class OpenResult
  {
    public required string Content { get; init; }
    public string? Path { get; init; }
  }

  public static async Task<OpenResult?> PickOpenAsync(Window owner)
  {
    var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
    {
      Title = "加载流程方案",
      AllowMultiple = false,
      // 第一项为默认过滤器；「所有文件」放首位，避免 .avflow 在 Linux 下不可选
      FileTypeFilter = [AllFilesType, SchemeFileType, JsonFileType, FilePickerFileTypes.All],
    });

    if (files is not { Count: > 0 })
      return null;

    var file = files[0];
    var path = file.TryGetLocalPath();
    await using var stream = await file.OpenReadAsync();
    using var reader = new StreamReader(stream, encoding: Encoding.UTF8);
    var content = await reader.ReadToEndAsync();
    return new OpenResult { Content = content, Path = path ?? file.Name };
  }

  public static async Task<string?> PickSaveAndWriteAsync(Window owner, string content, string? suggestedPath = null)
  {
    var suggestedName = BuildSuggestedFileName(suggestedPath);

    var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
    {
      Title = "另存为流程方案",
      SuggestedFileName = suggestedName,
      DefaultExtension = FlowSchemeFile.Extension.TrimStart('.'),
      FileTypeChoices = [SchemeFileType, JsonFileType, AllFilesType],
    });

    if (file == null)
      return null;

    await WriteTextAsync(file, content);
    return file.TryGetLocalPath() ?? file.Name;
  }

  private static string BuildSuggestedFileName(string? suggestedPath)
  {
    var baseName = string.IsNullOrEmpty(suggestedPath)
        ? "未命名方案"
        : Path.GetFileNameWithoutExtension(suggestedPath);
    if (!baseName.EndsWith(FlowSchemeFile.Extension, StringComparison.OrdinalIgnoreCase))
      baseName += FlowSchemeFile.Extension;
    return baseName;
  }

  public static async Task<bool> WriteTextAsync(IStorageFile file, string content)
  {
    await using var stream = await file.OpenWriteAsync();
    await using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    await writer.WriteAsync(content);
    return true;
  }
}
