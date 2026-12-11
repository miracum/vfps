using Microsoft.Extensions.Localization;
using Vfps.Data.Models;

namespace Vfps.Components;

/// <summary>
/// How a CSV job is described in the UI. Shared by the CSV Jobs page's grid and the home page's
/// recent-jobs list so the two can't drift apart - see <see cref="BatchStatusBadge"/> for the
/// status half.
/// </summary>
public static class BatchDisplay
{
    /// <summary>
    /// What identifies the job to a person: the uploaded file's name. An export has no uploaded
    /// file, so it's identified by the namespace it reads instead - the same thing its downloaded
    /// file is named after. Read defensively rather than via
    /// PseudonymizationJobAppService.ResolveSingleNamespaceMapping: this ends up in a list or grid
    /// cell, and a malformed row should render as "—" rather than throw the whole page's render
    /// away.
    /// </summary>
    public static string? Subject(PseudonymizationJob job) =>
        job.Direction == PseudonymizationJobDirection.Export
            ? job.ColumnMappings.FirstOrDefault()?.Namespace
            : job.OriginalFileName;

    /// <summary>
    /// A percentage as BbProgress can take it. The component writes its value into a CSS transform
    /// in the current culture, so under German "38,7" makes the whole declaration invalid and the
    /// bar draws full - a job at 39% looks finished. A whole number reads the same in every
    /// culture.
    /// </summary>
    public static double ProgressValue(double percent) => Math.Round(percent);

    /// <summary>
    /// Why rows counted in <see cref="PseudonymizationJob.SkippedRowCounts"/> under
    /// <paramref name="status"/> were left out, as a short phrase. A status without a label yet
    /// shows as itself - the word the report uses - rather than as a missing resource key.
    /// </summary>
    public static string SkipReason(string status, IStringLocalizer localizer)
    {
        var label = localizer[$"App.Batches.SkipReason.{status}"];
        return label.ResourceNotFound ? status : label.Value;
    }

    /// <summary>
    /// The longer explanation for <see cref="SkipReason"/>'s tooltip, ending with the status the
    /// report marks those rows with so they can be found in it.
    /// </summary>
    public static string SkipReasonHelp(string status, IStringLocalizer localizer)
    {
        var help = localizer[$"App.Batches.SkipReason.{status}.Help"];
        var reportHint = localizer["App.Batches.SkippedRowReportHint", status].Value;
        return help.ResourceNotFound ? reportHint : $"{help.Value} {reportHint}";
    }

    public static string DirectionLabel(
        PseudonymizationJobDirection direction,
        IStringLocalizer localizer
    ) =>
        direction switch
        {
            PseudonymizationJobDirection.Depseudonymize => localizer[
                "App.Batches.DirectionDepseudonymize"
            ],
            PseudonymizationJobDirection.Import => localizer["App.Batches.DirectionImport"],
            PseudonymizationJobDirection.Export => localizer["App.Batches.DirectionExport"],
            _ => localizer["App.Batches.DirectionPseudonymize"],
        };
}
