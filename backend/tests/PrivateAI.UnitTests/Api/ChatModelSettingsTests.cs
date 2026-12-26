using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Configuration;
using PrivateAI.Chat.Application;

namespace PrivateAI.UnitTests.Api;

/// <summary>
/// The chat models in the API's settings files, read the way the API reads them: appsettings.json, then
/// appsettings.{Environment}.json on top. The laptop runs as Development, the server as Production.
/// </summary>
public sealed class ChatModelSettingsTests
{
    [Fact]
    public void The_server_answers_with_qwen3_32b_without_thinking_and_an_8k_context()
    {
        var chat = Bind("Production");

        Assert.Equal("qwen3:32b", chat.DefaultModel);
        Assert.Equal(["qwen3:32b"], chat.AllowedModels);
        Assert.False(chat.ThinkFor("qwen3:32b"));
        // 32B q4 (±20 GB) + 4 chats × 8K + bge-m3 ≈ 31 GB VRAM: plan section 10.2. Keep OLLAMA_CONTEXT_LENGTH equal.
        Assert.Equal(8192, chat.ContextWindowTokens);
        Assert.Empty(Validate(chat));
    }

    [Fact]
    public void The_laptop_answers_with_llama_and_can_switch_to_qwen3_8b_without_thinking()
    {
        var chat = Bind("Development");

        Assert.Equal("llama3.1:8b-instruct-q4_K_M", chat.DefaultModel);
        Assert.Equal(["llama3.1:8b-instruct-q4_K_M", "llama3.2:3b-instruct-q4_K_M", "qwen3:8b"], chat.AllowedModels);
        Assert.False(chat.ThinkFor("qwen3:8b"));
        Assert.Null(chat.ThinkFor("llama3.1:8b-instruct-q4_K_M"));
        Assert.Equal(4096, chat.ContextWindowTokens);
        Assert.Empty(Validate(chat));
    }

    [Fact]
    public void Models_are_only_listed_per_environment_so_the_server_never_offers_the_laptops_models()
    {
        // .NET merges lists from the two files by position: a server list of one model on top of a laptop list
        // of three would still offer the laptop's second and third model.
        var shared = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json")
            .Build()
            .GetSection(ChatOptions.SectionName);

        Assert.Null(shared[nameof(ChatOptions.DefaultModel)]);
        Assert.False(shared.GetSection(nameof(ChatOptions.AllowedModels)).Exists());
        Assert.False(shared.GetSection(nameof(ChatOptions.ModelsWithThinkingOff)).Exists());
    }

    private static ChatOptions Bind(string environment)
    {
        var chat = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json")
            .AddJsonFile($"appsettings.{environment}.json")
            .Build()
            .GetSection(ChatOptions.SectionName)
            .Get<ChatOptions>()!;
        chat.SystemPrompt = SomeCustomer.Settings.SystemPrompt; // comes from the customer's folder
        return chat;
    }

    private static List<ValidationResult> Validate(ChatOptions options)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(options, new ValidationContext(options), results, validateAllProperties: true);
        return results;
    }
}
