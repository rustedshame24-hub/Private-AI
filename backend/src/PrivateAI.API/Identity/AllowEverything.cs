using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.API.Identity;

/// <summary>The access policy until people log in: there is one user, who may do everything.</summary>
internal sealed class AllowEverything : IAccessPolicy
{
    public bool Allows(ICurrentUser user, string moduleName, string useCaseName) => true;
}
