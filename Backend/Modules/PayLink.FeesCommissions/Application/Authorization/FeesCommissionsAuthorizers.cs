using PayLink.Contracts.Security;
using PayLink.FeesCommissions.Application.Commands.CreateFeeRule;
using PayLink.FeesCommissions.Application.Commands.UpdateFeeRule;
using PayLink.FeesCommissions.Application.Queries.CalculateFee;
using PayLink.FeesCommissions.Application.Queries.GetCommissions;
using PayLink.FeesCommissions.Application.Queries.GetFeeRules;
using PayLink.FeesCommissions.Application.Services;

namespace PayLink.FeesCommissions.Application.Authorization;

internal sealed class CreateFeeRuleAuthorizer(CommissionAccessPolicy policy) : IRequestAuthorizer<CreateFeeRuleCommand>
{
    public Task AuthorizeAsync(CreateFeeRuleCommand request, ICurrentUser currentUser, CancellationToken ct)
    {
        policy.EnsureAdmin();
        return Task.CompletedTask;
    }
}

internal sealed class UpdateFeeRuleAuthorizer(CommissionAccessPolicy policy) : IRequestAuthorizer<UpdateFeeRuleCommand>
{
    public Task AuthorizeAsync(UpdateFeeRuleCommand request, ICurrentUser currentUser, CancellationToken ct)
    {
        policy.EnsureAdmin();
        return Task.CompletedTask;
    }
}

internal sealed class GetFeeRulesAuthorizer(CommissionAccessPolicy policy) : IRequestAuthorizer<GetFeeRulesQuery>
{
    public Task AuthorizeAsync(GetFeeRulesQuery request, ICurrentUser currentUser, CancellationToken ct)
    {
        policy.EnsureStaff();
        return Task.CompletedTask;
    }
}

internal sealed class GetCommissionsAuthorizer(CommissionAccessPolicy policy) : IRequestAuthorizer<GetCommissionsQuery>
{
    public Task AuthorizeAsync(GetCommissionsQuery request, ICurrentUser currentUser, CancellationToken ct)
    {
        policy.ResolveAgentFilter(request.AgentId);
        return Task.CompletedTask;
    }
}

internal sealed class CalculateFeeAuthorizer(CommissionAccessPolicy policy) : IRequestAuthorizer<CalculateFeeQuery>
{
    public Task AuthorizeAsync(CalculateFeeQuery request, ICurrentUser currentUser, CancellationToken ct)
    {
        policy.EnsureAuthenticated();
        return Task.CompletedTask;
    }
}
