using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Panel.Commands.RecordPanelVerdict;
using Fdd.Core.Features.WorkItems.Commands.ClaimJob;
using Fdd.Core.Features.WorkItems.Commands.RecordHandoff;

namespace Fdd.Core.Tests.Features.Panel;

/// <summary>The steps of full agentic work that many tests take: hand-offs and agent panels.</summary>
internal static class PanelSteps
{
    public const string HandoffText = "Done as the job asks: see the records. The next stage checks the result and goes on.";

    /// <summary>The hand-off that an agent records before it ends a stage.</summary>
    public static async Task Handoff(this CoreTestHost host, Guid id, string job)
    {
        var recorded = await host.Send(new RecordHandoffCommand(id, job, HandoffText));
        Assert.True(recorded.IsSuccess, recorded.ToString());
    }

    /// <summary>
    /// A panel round: each expert claims its panel job and gives its verdict. A runner starts a fresh session for each;
    /// here the same agent acts for all three. Returns the result of the last verdict.
    /// </summary>
    public static async Task<PanelResult> RunPanel(this CoreTestHost host, Guid agent, Guid id,
        PanelOutcome security = PanelOutcome.Clear, PanelOutcome hosting = PanelOutcome.Clear, PanelOutcome coding = PanelOutcome.Clear)
    {
        host.ActAs(agent);
        PanelResult? last = null;
        foreach (var (expert, outcome) in new[] { (PanelExpert.Security, security), (PanelExpert.Hosting, hosting), (PanelExpert.Coding, coding) })
        {
            var claimed = await host.Send(new ClaimJobCommand(id));
            Assert.True(claimed.IsSuccess, claimed.ToString());
            Assert.Equal(WorkItem.PanelJobFor(expert), claimed.Value.Job);
            var verdict = await host.Send(new RecordPanelVerdictCommand(id, expert, outcome,
                outcome == PanelOutcome.Clear ? $"Checked as the {expert} expert: nothing to fix." : $"The {expert} expert found: rounding is wrong."));
            Assert.True(verdict.IsSuccess, verdict.ToString());
            last = verdict.Value;
        }
        return last!;
    }
}
