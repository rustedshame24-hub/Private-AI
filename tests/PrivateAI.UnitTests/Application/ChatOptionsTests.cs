using System.ComponentModel.DataAnnotations;
using PrivateAI.Application.Chat;

namespace PrivateAI.UnitTests.Application;

public sealed class ChatOptionsTests
{
    [Fact]
    public void Sensible_settings_are_valid()
    {
        Assert.Empty(Validate(ValidOptions()));
    }

    [Fact]
    public void Default_model_must_be_one_of_the_allowed_models()
    {
        var options = ValidOptions();
        options.DefaultModel = "llama9:70b";

        var error = Assert.Single(Validate(options));

        Assert.Contains(nameof(ChatOptions.DefaultModel), error.MemberNames);
    }

    [Fact]
    public void Reply_reserve_must_leave_room_for_the_history()
    {
        var options = ValidOptions();
        options.ReplyTokenReserve = options.ContextWindowTokens;

        var error = Assert.Single(Validate(options));

        Assert.Contains(nameof(ChatOptions.ReplyTokenReserve), error.MemberNames);
    }

    private static ChatOptions ValidOptions() => new()
    {
        DefaultModel = "llama3.1:8b-instruct-q4_K_M",
        AllowedModels = ["llama3.1:8b-instruct-q4_K_M", "llama3.2:3b-instruct-q4_K_M"],
        SystemPrompt = "Kamu asisten.",
        ContextWindowTokens = 4096,
        ReplyTokenReserve = 1024,
        MaxMessageLength = 8000,
    };

    private static List<ValidationResult> Validate(ChatOptions options)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(options, new ValidationContext(options), results, validateAllProperties: true);
        return results;
    }
}
