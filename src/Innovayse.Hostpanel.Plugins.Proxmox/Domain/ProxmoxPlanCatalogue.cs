using System.Globalization;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// The plans the operator wrote in the plugin's settings, one per line as
/// <c>name, cores, memory in MiB, disk in GiB</c>. A line that is not in that form is a mistake in the settings and is
/// never skipped: reading it throws a <see cref="ProxmoxSettingException"/>, which no retry cures, so no server is made
/// from half a catalogue.
/// </summary>
internal sealed class ProxmoxPlanCatalogue
{
    /// <summary>The separator between the parts of a plan line.</summary>
    private const char PartSeparator = ',';

    /// <summary>The separator between lines.</summary>
    private const char LineSeparator = '\n';

    /// <summary>The number of parts a plan line has.</summary>
    private const int PartCount = 4;

    /// <summary>The position of the name in a plan line.</summary>
    private const int NamePart = 0;

    /// <summary>The position of the number of processors in a plan line.</summary>
    private const int CoresPart = 1;

    /// <summary>The position of the memory in a plan line.</summary>
    private const int MemoryPart = 2;

    /// <summary>The position of the disk size in a plan line.</summary>
    private const int DiskPart = 3;

    /// <summary>The message of a line that does not have four parts; the line number is filled in.</summary>
    private const string WrongPartCountFormat =
        "Line {0} of the plans setting does not have four parts. Expected: name, cores, memory in MiB, disk in GiB.";

    /// <summary>The message of a line with an empty name; the line number is filled in.</summary>
    private const string EmptyNameFormat =
        "Line {0} of the plans setting has no name. Expected: name, cores, memory in MiB, disk in GiB.";

    /// <summary>
    /// The message of a line with a number that is not a whole number above zero; the line number is filled in.
    /// </summary>
    private const string NotPositiveFormat =
        "Line {0} of the plans setting has a number that is not a whole number above zero. "
        + "Expected: name, cores, memory in MiB, disk in GiB.";

    /// <summary>The message of a line that repeats the name of an earlier plan; the line number is filled in.</summary>
    private const string DuplicateNameFormat =
        "Line {0} of the plans setting repeats the name of an earlier plan. Expected: each name once.";

    /// <summary>Initializes the catalogue.</summary>
    /// <param name="plans">The plans, each name once.</param>
    private ProxmoxPlanCatalogue(IReadOnlyList<ProxmoxPlan> plans)
    {
        Plans = plans;
    }

    /// <summary>Gets the plans in the order they were written.</summary>
    public IReadOnlyList<ProxmoxPlan> Plans { get; }

    /// <summary>Reads the plans setting.</summary>
    /// <param name="text">The setting's text, or <see langword="null"/> when none is saved.</param>
    /// <returns>The catalogue; empty when the text holds no line.</returns>
    /// <exception cref="ProxmoxSettingException">
    /// A line does not have four parts, has no name, has a number that is not a whole number above zero, or repeats a
    /// name. The message names the fault and the line number only.
    /// </exception>
    public static ProxmoxPlanCatalogue Parse(string? text)
    {
        var plans = new List<ProxmoxPlan>();
        var lines = (text ?? string.Empty).Split(LineSeparator);
        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index].Trim();
            if (line.Length == 0)
            {
                continue;
            }

            var plan = ParseLine(line, index + 1);
            if (plans.Any(existing => string.Equals(existing.Name, plan.Name, StringComparison.Ordinal)))
            {
                throw Fault(DuplicateNameFormat, index + 1);
            }

            plans.Add(plan);
        }

        return new ProxmoxPlanCatalogue(plans);
    }

    /// <summary>Finds a plan by the name a product selects.</summary>
    /// <param name="name">The plan name.</param>
    /// <returns>The plan, or <see langword="null"/> when no plan has the name.</returns>
    public ProxmoxPlan? Find(string name)
    {
        return Plans.FirstOrDefault(plan => string.Equals(plan.Name, name, StringComparison.Ordinal));
    }

    /// <summary>
    /// Names the plan a machine of a given size is on. A machine fits a plan when its processors and memory are the
    /// plan's and its disk is at least the plan's, because a disk only grows; of the plans it fits, the one with the
    /// largest disk wins.
    /// </summary>
    /// <param name="cores">The machine's processors, or <see langword="null"/> when unknown.</param>
    /// <param name="memoryBytes">The machine's memory in bytes, or <see langword="null"/> when unknown.</param>
    /// <param name="diskBytes">The machine's boot disk in bytes, or <see langword="null"/> when unknown.</param>
    /// <returns>
    /// The plan name, or <see langword="null"/> when a figure is unknown, no plan fits, or two plans fit equally well.
    /// </returns>
    public string? Match(int? cores, long? memoryBytes, long? diskBytes)
    {
        if (cores is null || memoryBytes is null || diskBytes is null)
        {
            return null;
        }

        var fitting = Plans
            .Where(plan => plan.Cores == cores && plan.MemoryBytes == memoryBytes && plan.DiskBytes <= diskBytes)
            .ToList();
        if (fitting.Count == 0)
        {
            return null;
        }

        var largest = fitting.Max(plan => plan.DiskGiB);
        var best = fitting.Where(plan => plan.DiskGiB == largest).ToList();
        return best.Count == 1 ? best[0].Name : null;
    }

    /// <summary>Reads one plan line.</summary>
    /// <param name="line">The trimmed, non-empty line.</param>
    /// <param name="lineNumber">The number of the line, counting from one.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="ProxmoxSettingException">The line is not a plan.</exception>
    private static ProxmoxPlan ParseLine(string line, int lineNumber)
    {
        var parts = line.Split(PartSeparator, StringSplitOptions.TrimEntries);
        if (parts.Length != PartCount)
        {
            throw Fault(WrongPartCountFormat, lineNumber);
        }

        if (parts[NamePart].Length == 0)
        {
            throw Fault(EmptyNameFormat, lineNumber);
        }

        if (!TryPositive(parts[CoresPart], out var cores)
            || !TryPositive(parts[MemoryPart], out var memory)
            || !TryPositive(parts[DiskPart], out var disk))
        {
            throw Fault(NotPositiveFormat, lineNumber);
        }

        return new ProxmoxPlan(parts[NamePart], cores, memory, disk);
    }

    /// <summary>Reads a whole number above zero.</summary>
    /// <param name="text">The text.</param>
    /// <param name="value">The number when the text is one; otherwise zero.</param>
    /// <returns><see langword="true"/> when the text is a whole number above zero.</returns>
    private static bool TryPositive(string text, out int value)
    {
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value > 0;
    }

    /// <summary>Builds the exception for a bad line.</summary>
    /// <param name="format">The fixed message of the fault, with the line number as its only placeholder.</param>
    /// <param name="lineNumber">The number of the line, counting from one.</param>
    /// <returns>The exception, which names the fault and the line number and nothing the line held.</returns>
    private static ProxmoxSettingException Fault(string format, int lineNumber)
    {
        return new ProxmoxSettingException(string.Format(CultureInfo.InvariantCulture, format, lineNumber));
    }
}
