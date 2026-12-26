using PrivateAI.Chat.Application;
using PrivateAI.Infrastructure.Customers;

namespace PrivateAI.UnitTests.Api;

/// <summary>A customer for tests that only need one: every source on, no connectors, the models of the environment.</summary>
internal static class SomeCustomer
{
    public static readonly CustomerSettings Settings =
        new("Uji", "1", "Kamu asisten.", AnswerSourceSettings.Standard, LateAfter: null, Models: null, Connectors: []);
}
