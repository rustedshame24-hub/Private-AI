using System.ComponentModel.DataAnnotations;
using PrivateAI.Chat.Application;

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

    [Fact]
    public void Thinking_is_turned_off_only_for_the_models_listed_and_otherwise_left_to_the_model_server()
    {
        var options = ValidOptions();
        options.AllowedModels.Add("qwen3:8b");
        options.ModelsWithThinkingOff = ["qwen3:8b"];

        Assert.False(options.ThinkFor("qwen3:8b"));
        Assert.Null(options.ThinkFor("llama3.1:8b-instruct-q4_K_M"));
    }

    [Fact]
    public void Thinking_can_only_be_turned_off_for_an_allowed_model()
    {
        // A typo ("qwen3-8b") would otherwise leave thinking on without any warning.
        var options = ValidOptions();
        options.ModelsWithThinkingOff = ["qwen3-8b"];

        var error = Assert.Single(Validate(options));

        Assert.Contains(nameof(ChatOptions.ModelsWithThinkingOff), error.MemberNames);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(0.7)]
    [InlineData(2.0)]
    public void A_temperature_from_0_to_2_is_valid(double temperature)
    {
        var options = ValidOptions();
        options.Temperature = temperature;

        Assert.Empty(Validate(options));
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(2.1)]
    public void A_temperature_outside_0_to_2_is_refused(double temperature)
    {
        var options = ValidOptions();
        options.Temperature = temperature;

        var error = Assert.Single(Validate(options));

        Assert.Contains(nameof(ChatOptions.Temperature), error.MemberNames);
    }

    [Fact]
    public void Without_a_temperature_each_model_keeps_its_own()
    {
        Assert.Null(ValidOptions().Temperature);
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
