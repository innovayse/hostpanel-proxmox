using System.Globalization;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// The plans the operator wrote in the plugin's settings, one per line as <c>name, cores, memory in MiB, disk in
/// GiB</c>. A
/// line that is not in that form is a mistake in the settings and is never skipped: reading it throws, so no server is
/// made
/// from half a catalogue.
/// </summary>
public sealed class ProxmoxPlanCatalogue
{
    /// <summary>The separator between the parts of a plan line.</summary>
    private const char PartSeparator = ',';

    /// <summary>The separator between lines.</summary>
    private const char LineSeparator = '\n';

    /// <summary>The number of parts a plan line has.</summary>
    private const int PartCount = 4;

    /// <summary>The plans, in the order they were written.</summary>
    private readonly IReadOnlyList<ProxmoxPlan> _plans;

    /// <summary>Initializes the catalogue.</summary>
    /// <param name="plans">The plans, each name once.</param>
    private ProxmoxPlanCatalogue(IReadOnlyList<ProxmoxPlan> plans)
    {
        _plans = plans;
    }

    /// <summary>Gets the plans in the order they were written.</summary>
    public IReadOnlyList<ProxmoxPlan> Plans => _plans;

    /// <summary>Reads the plans setting.</summary>
    /// <param name="text">The setting's text, or <see langword="null"/> when none is saved.</param>
    /// <returns>The catalogue; empty when the text holds no line.</returns>
    /// <exception cref="FormatException">
    /// A line does not have four parts, a number is not a whole number above zero, or a name is empty or repeated. The
    /// message names the line number only.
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

            var plan = ParseLine(line) ?? throw Malformed(index + 1);
            if (plans.Any(existing => string.Equals(existing.Name, plan.Name, StringComparison.Ordinal)))
            {
                throw Malformed(index + 1);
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
        return _plans.FirstOrDefault(plan => string.Equals(plan.Name, name, StringComparison.Ordinal));
    }

    /// <summary>
    /// Names the plan a machine of a given size is on. A machine fits a plan when its processors and memory are the
    /// plan's
    /// and its disk is at least the plan's, because a disk only grows; of the plans it fits, the one with the largest
    /// disk wins.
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

        var fitting = _plans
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
    /// <returns>The plan, or <see langword="null"/> when the line is not a plan.</returns>
    private static ProxmoxPlan? ParseLine(string line)
    {
        var parts = line.Split(PartSeparator, StringSplitOptions.TrimEntries);
        if (parts.Length != PartCount || parts[0].Length == 0)
        {
            return null;
        }

        if (!TryPositive(parts[1], out var cores)
            || !TryPositive(parts[2], out var memory)
            || !TryPositive(parts[3], out var disk))
        {
            return null;
        }

        return new ProxmoxPlan(parts[0], cores, memory, disk);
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
    /// <param name="lineNumber">The number of the line, counting from one.</param>
    /// <returns>The exception, which names the line number and nothing the line held.</returns>
    private static FormatException Malformed(int lineNumber)
    {
        return new FormatException(
            string.Create(CultureInfo.InvariantCulture, $"The plans setting is malformed at line {lineNumber}."));
    }
}
