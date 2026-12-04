using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace POS.WinUI.Core.Services;

internal readonly record struct AiChatScope(Guid EmployeeId, Guid StoreId);

internal sealed record AiChatExchange(
    Guid Id, string Prompt, DateTimeOffset SentAt,
    string? Reply = null, DateTimeOffset? RepliedAt = null,
    POS.Contracts.V1.AI.AiOrderProposalResponse? OrderProposal = null);

internal sealed record AiChatHistory(
    List<AiChatExchange> Exchanges, string? Summary = null, int SummarizedHistoryCount = 0)
{
    internal static AiChatHistory Empty() => new([]);
}

public sealed class AiChatHistoryStore
{
    private readonly string _directory;

    public AiChatHistoryStore() : this(Path.Combine(LocalDeviceSettingsService.AppDataDirectory, "ai-chat"))
    {
    }

    public AiChatHistoryStore(string directory) => _directory = directory;

    internal AiChatHistory Load(AiChatScope scope)
    {
        var path = FilePath(scope);
        try
        {
            var content = ProtectedData.Unprotect(File.ReadAllBytes(path), Entropy(scope), DataProtectionScope.CurrentUser);
            return JsonSerializer.Deserialize<AiChatHistory>(content) ?? throw new JsonException();
        }
        catch (IOException exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return AiChatHistory.Empty();
        }
    }

    internal void Save(AiChatScope scope, AiChatHistory history)
    {
        Directory.CreateDirectory(_directory);
        var path = FilePath(scope);
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        var content = ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(history),
            Entropy(scope), DataProtectionScope.CurrentUser);
        try
        {
            File.WriteAllBytes(temporary, content);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private string FilePath(AiChatScope scope) => Path.Combine(_directory, $"{scope.EmployeeId:N}-{scope.StoreId:N}.bin");

    private static byte[] Entropy(AiChatScope scope) =>
        Encoding.UTF8.GetBytes($"OraPOS.ai-chat:{scope.EmployeeId:N}:{scope.StoreId:N}");
}
