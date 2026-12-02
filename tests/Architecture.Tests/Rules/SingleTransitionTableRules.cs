using System.Text.RegularExpressions;
using Architecture.Tests.Support;

namespace Architecture.Tests.Rules;

/// <summary>
/// ADR 0012 item 3 (v0 slice 2): <c>Fines.Application.Pipeline.StepTransition</c> is the only place that maps
/// a step outcome to a next step. A mapping elsewhere shows up as a file that refers to <c>PipelineStep</c> and
/// also to an outcome enum member (<c>CaptureOutcome.Duplicate</c>, <c>nameof(...)</c> of one) or an outcome name
/// literal (<c>"Duplicate"</c>). The domain (no <c>PipelineStep</c>) and handlers (which return the entity's
/// outcome without naming members) never match.
/// </summary>
public static class SingleTransitionTableRules
{
    public const string TransitionTableFile = "StepTransition.cs";

    private const RegexOptions Opt = RegexOptions.Compiled | RegexOptions.CultureInvariant;

    private static readonly Regex PipelineStepUse = new(@"\bPipelineStep\b", Opt);

    private static readonly Regex OutcomeReference = new(
        @"\b(CaptureOutcome|VehicleIdentificationOutcome|DriverIdentificationOutcome|ClassificationOutcome|DeadlineCheckOutcome|RoutingDecision)\.[A-Z]\w*"
        + @"|""(Registered|Duplicate|Identified|NotInFleet|NoActiveRental|Classified|WithinDeadline|NearDeadline|Expired|DriverNomination|Billing|ManualReview)""",
        Opt);

    public static IEnumerable<Violation> OnlyStepTransitionMapsOutcomesToSteps(RepoLayout layout)
    {
        var files = SourceFiles.Enumerate(layout.Src, ".cs").ToList();
        if (!files.Any(f => Path.GetFileName(f) == TransitionTableFile))
        {
            return [new Violation(layout.Relative(layout.Src), 0, $"{TransitionTableFile} not found under src/ (rule would pass vacuously)", "")];
        }

        return files
            .Where(f => Path.GetFileName(f) != TransitionTableFile)
            .Where(f => PipelineStepUse.IsMatch(SourceFiles.ReadForScan(f)))
            .SelectMany(f => SourceFiles.Find(layout, f, OutcomeReference,
                "Outcome-to-step mapping outside StepTransition (ADR 0012 item 3): use StepTransition.Next"));
    }
}
