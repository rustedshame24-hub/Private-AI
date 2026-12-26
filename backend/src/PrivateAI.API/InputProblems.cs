using Microsoft.AspNetCore.Http.HttpResults;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.API;

/// <summary>The HTTP answer for input a use case refused.</summary>
internal static class InputProblems
{
    /// <summary>400 with the field at fault and why (RFC 7807 validation problem).</summary>
    public static ValidationProblem ToValidationProblem(this InvalidInput invalid) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [invalid.Field] = [invalid.Error] });
}
