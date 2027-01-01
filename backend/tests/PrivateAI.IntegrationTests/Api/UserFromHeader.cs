using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.API.Identity;
using PrivateAI.SharedKernel.Identity;
using PrivateAI.TestSupport;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>What a login will do (R7): say on whose behalf a request runs, before anything else. Here a header says it.</summary>
internal sealed class UserFromHeader : IStartupFilter
{
    private const string UserHeader = "X-Test-User";
    private const string TenantHeader = "X-Test-Tenant";

    /// <summary>A client whose every request is this user's.</summary>
    public static HttpClient ClientOf(ApiTestHost api, FixedUser user)
    {
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Add(UserHeader, user.UserId.Value.ToString());
        client.DefaultRequestHeaders.Add(TenantHeader, user.TenantId.Value.ToString());
        return client;
    }

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use((HttpContext context, RequestDelegate rest) =>
        {
            context.RequestServices.GetRequiredService<RequestUser>().ActAs(
                new UserId(Guid.Parse(context.Request.Headers[UserHeader].ToString())),
                new TenantId(Guid.Parse(context.Request.Headers[TenantHeader].ToString())));
            return rest(context);
        });
        next(app);
    };
}
