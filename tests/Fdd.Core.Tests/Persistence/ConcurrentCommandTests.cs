using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Approvals.Commands.RecordDecision;
using Fdd.Core.Features.Settings.Commands.ApplyPreset;
using Fdd.Core.Features.Settings.Commands.ChangeSetting;
using Fdd.Core.Features.WorkItems.Commands.ClaimJob;
using Fdd.Core.Features.WorkItems.Commands.CreateFeature;
using Fdd.Core.Features.WorkItems.Commands.SubmitFeature;
using Fdd.Core.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Fdd.Core.Tests.Persistence;

/// <summary>
/// Two people act on the same work item at the same moment, as on a team server: both commands read the item before
/// either saves. The outcome must be the same as if they had come one after the other.
/// </summary>
public sealed class ConcurrentCommandTests : IAsyncLifetime
{
    private static readonly AsyncLocal<TestUser?> Caller = new();

    private readonly Rendezvous _rendezvous = new();
    private CoreTestHost _host = null!;
    private Guid _author, _alex, _blair, _dana, _eli;

    public async ValueTask InitializeAsync()
    {
        _host = await CoreTestHost.Start(services =>
        {
            // Each racing command acts as its own person; everything else as the host's user.
            services.Replace(ServiceDescriptor.Scoped<ICurrentUser>(sp => Caller.Value ?? sp.GetRequiredService<TestUser>()));
            services.AddSingleton(_rendezvous);
            services.AddScoped(typeof(IPipelineBehavior<,>), typeof(RendezvousBehavior<,>)); // innermost: right after the handler
        });
        var owner = await _host.AddPerson("Pat Owner", BuiltInRoles.ProjectOwner);
        _author = await _host.AddPerson("Sam Author", BuiltInRoles.Stakeholder);
        _alex = await _host.AddPerson("Alex Approver", BuiltInRoles.Stakeholder);
        _blair = await _host.AddPerson("Blair Approver", BuiltInRoles.Stakeholder);
        _dana = await _host.AddPerson("Dana Developer", BuiltInRoles.Developer);
        _eli = await _host.AddPerson("Eli Developer", BuiltInRoles.Developer);
        _host.ActAs(owner);
        await _host.Send(new ApplyPresetCommand(Presets.SmallTeam));
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task Two_required_approvers_approving_at_once_accept_the_feature()
    {
        var id = await Submitted(_alex, _blair);

        var (alex, blair) = await Race(
            _alex, new RecordDecisionCommand(id, ApprovalDecision.Approved, null),
            _blair, new RecordDecisionCommand(id, ApprovalDecision.Approved, null));

        Assert.True(alex.IsSuccess, alex.ToString());
        Assert.True(blair.IsSuccess, blair.ToString());
        Assert.Equal(WorkItemStatus.Accepted, await _host.Db(db => db.WorkItems.Where(w => w.Id == id).Select(w => w.Status).SingleAsync()));
    }

    [Fact]
    public async Task Two_developers_claiming_at_once_get_one_claim_and_one_refusal()
    {
        var id = await Submitted(_alex);
        await As(_alex, new RecordDecisionCommand(id, ApprovalDecision.Approved, null));

        var (dana, eli) = await Race(_dana, new ClaimJobCommand(id), _eli, new ClaimJobCommand(id));

        // Whichever save lands first wins, as with two real people; the other is told the job is taken.
        Assert.False(dana.IsSuccess && eli.IsSuccess, "Both developers were told they hold the job.");
        Assert.True(dana.IsSuccess || eli.IsSuccess, $"Nobody got the job: {dana} / {eli}");
        var loser = dana.IsSuccess ? eli : dana;
        Assert.Equal(ErrorKind.Conflict, loser.Error!.Kind);
        Assert.Contains("Another developer claimed this", loser.Error.Message);
        Assert.Equal(dana.IsSuccess ? _dana : _eli, await _host.Db(db => db.WorkItems.Where(w => w.Id == id).Select(w => w.ClaimedById).SingleAsync()));
    }

    private async Task<Guid> Submitted(params Guid[] approvers)
    {
        var id = (await As(_author, new CreateFeatureCommand("Pay with a gift card", "At checkout."))).Value;
        var submitted = await As(_author, new SubmitFeatureCommand(id, approvers.Select(ApproverRef.Person).ToList()));
        Assert.True(submitted.IsSuccess, submitted.ToString());
        return id;
    }

    /// <summary>
    /// Runs the first command until its handler is done (it has read the item and decided), then the second, and only
    /// then lets both save: the window in which two people really do act on the same data.
    /// </summary>
    private async Task<(TFirst First, TSecond Second)> Race<TFirst, TSecond>(
        Guid firstPerson, ICommand<TFirst> first, Guid secondPerson, ICommand<TSecond> second)
        where TFirst : Result, IFailable<TFirst>
        where TSecond : Result, IFailable<TSecond>
    {
        _rendezvous.Arm(parties: 2);
        var a = Task.Run(() => As(firstPerson, first));
        await _rendezvous.FirstArrived;
        var b = Task.Run(() => As(secondPerson, second));
        return (await a, await b);
    }

    private async Task<TResult> As<TResult>(Guid person, ICommand<TResult> command)
        where TResult : Result, IFailable<TResult>
    {
        _host.ActAs(person); // for the role list
        Caller.Value = new TestUser { PersonId = person, ProjectId = _host.ProjectId, Roles = [.. _host.User.Roles] };
        return await _host.Send(command);
    }

    /// <summary>Holds the first arrivals after their handlers until all parties have arrived; later passes go straight through.</summary>
    internal sealed class Rendezvous
    {
        private readonly Lock _lock = new();
        private TaskCompletionSource _all = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private TaskCompletionSource _first = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _waiting;

        public Task FirstArrived => _first.Task;

        public void Arm(int parties)
        {
            lock (_lock)
            {
                _waiting = parties;
                _all = new(TaskCreationOptions.RunContinuationsAsynchronously);
                _first = new(TaskCreationOptions.RunContinuationsAsynchronously);
            }
        }

        public Task Arrive()
        {
            lock (_lock)
            {
                if (_waiting == 0)
                    return Task.CompletedTask;
                _first.TrySetResult();
                if (--_waiting == 0)
                    _all.TrySetResult();
                return _all.Task;
            }
        }
    }

    internal sealed class RendezvousBehavior<TCommand, TResult>(Rendezvous rendezvous) : IPipelineBehavior<TCommand, TResult>
        where TCommand : ICommand<TResult>
        where TResult : Result, IFailable<TResult>
    {
        public async Task<TResult> Handle(TCommand command, HandlerDelegate<TResult> next, CancellationToken ct)
        {
            var result = await next();
            await rendezvous.Arrive().WaitAsync(TimeSpan.FromSeconds(10), ct);
            return result;
        }
    }
}
