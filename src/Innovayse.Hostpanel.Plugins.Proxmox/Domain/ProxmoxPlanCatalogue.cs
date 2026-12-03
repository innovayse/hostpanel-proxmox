using System.Globalization;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// The plans the operator wrote in the plugin's settings, one per line as
/// <c>name, cores, memory in MiB, disk in GiB</c>, optionally followed by limits written as <c>key=value</c>
/// (<c>cpulimit</c>, <c>cpuunits</c>, <c>rate</c>, <c>mbps</c>, <c>iops</c> and <c>traffic</c>, see
/// <see cref="ProxmoxPlanLimits"/>). A line that is not in that form is a mistake in the settings and is
/// never skipped: reading it throws a <see cref="ProxmoxSettingException"/>, which no retry cures, so no server is made
/// from half a catalogue.
/// </summary>
internal sealed class ProxmoxPlanCatalogue
{
    /// <summary>The separator between the parts of a plan line.</summary>
    private const char PartSeparator = ',';

    /// <summary>The separator between lines.</summary>
    private const char LineSeparator = '\n';

    /// <summary>The number of fixed parts a plan line starts with, before its optional limits.</summary>
    private const int PartCount = 4;

    /// <summary>The separator between the key and the value of a limit.</summary>
    private const char LimitSeparator = '=';

    /// <summary>The key of the processor time cap.</summary>
    private const string CpuLimitKey = "cpulimit";

    /// <summary>The key of the processor weight.</summary>
    private const string CpuUnitsKey = "cpuunits";

    /// <summary>The key of the network rate cap.</summary>
    private const string RateKey = "rate";

    /// <summary>The key of the disk transfer cap.</summary>
    private const string DiskMBpsKey = "mbps";

    /// <summary>The key of the disk operations cap.</summary>
    private const string DiskIopsKey = "iops";

    /// <summary>The key of the traffic allowance.</summary>
    private const string TrafficKey = "traffic";

    /// <summary>The most processors <c>cpulimit</c> may name, the largest value Proxmox VE accepts.</summary>
    private const int MaxCpuLimit = 128;

    /// <summary>The lowest and highest <c>cpuunits</c> Proxmox VE accepts.</summary>
    private const int MinCpuUnits = 1;

    /// <summary>The highest <c>cpuunits</c> Proxmox VE accepts.</summary>
    private const int MaxCpuUnits = 262144;

    /// <summary>The highest figure a rate, a transfer cap or an operations cap may name.</summary>
    private const int MaxRate = 1_000_000;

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
        "Line {0} of the plans setting does not have four parts. "
        + "Expected: name, cores, memory in MiB, disk in GiB, then optional limits as key=value.";

    /// <summary>The message of a limit that is unknown, repeated, or out of range; the line number is filled in.</summary>
    private const string BadLimitFormat =
        "Line {0} of the plans setting has a limit that is unknown, repeated or out of range. "
        + "Expected: cpulimit, cpuunits, rate, mbps, iops or traffic, each once, as key=value.";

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
    /// Finds the plan a machine of a given size is on, by the rule of <see cref="Match"/>.
    /// </summary>
    /// <param name="cores">The machine's processors, or <see langword="null"/> when unknown.</param>
    /// <param name="memoryBytes">The machine's memory in bytes, or <see langword="null"/> when unknown.</param>
    /// <param name="diskBytes">The machine's boot disk in bytes, or <see langword="null"/> when unknown.</param>
    /// <returns>The plan, or <see langword="null"/> when none fits uniquely.</returns>
    public ProxmoxPlan? MatchPlan(int? cores, long? memoryBytes, long? diskBytes)
    {
        var name = Match(cores, memoryBytes, diskBytes);
        return name is null ? null : Find(name);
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
        if (parts.Length < PartCount)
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

        var limits = ParseLimits(parts.Skip(PartCount).ToList(), lineNumber);
        return new ProxmoxPlan(parts[NamePart], cores, memory, disk, limits);
    }

    /// <summary>Reads the optional limits after the four sizes of a plan line.</summary>
    /// <param name="parts">The parts after the fourth, each expected as <c>key=value</c>.</param>
    /// <param name="lineNumber">The number of the line, counting from one.</param>
    /// <returns>The limits; none when there are no parts.</returns>
    /// <exception cref="ProxmoxSettingException">A part is not a known limit, repeats one, or is out of range.</exception>
    private static ProxmoxPlanLimits? ParseLimits(IReadOnlyList<string> parts, int lineNumber)
    {
        if (parts.Count == 0)
        {
            return null;
        }

        var values = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var part in parts)
        {
            var pair = part.Split(LimitSeparator, 2, StringSplitOptions.TrimEntries);
            if (pair.Length != 2 || values.ContainsKey(pair[0]) || !TryLimit(pair[0], pair[1], out var value))
            {
                throw Fault(pair.Length == 2 ? BadLimitFormat : WrongPartCountFormat, lineNumber);
            }

            values[pair[0]] = value;
        }

        return new ProxmoxPlanLimits(
            values.TryGetValue(CpuLimitKey, out var cpuLimit) ? cpuLimit : null,
            values.TryGetValue(CpuUnitsKey, out var cpuUnits) ? cpuUnits : null,
            values.TryGetValue(RateKey, out var rate) ? rate : null,
            values.TryGetValue(DiskMBpsKey, out var mbps) ? mbps : null,
            values.TryGetValue(DiskIopsKey, out var iops) ? iops : null,
            values.TryGetValue(TrafficKey, out var traffic) ? traffic : null);
    }

    /// <summary>Reads one limit and judges its range.</summary>
    /// <param name="key">The key of the limit.</param>
    /// <param name="text">The text of its value.</param>
    /// <param name="value">The value when the limit is known and in range; otherwise zero.</param>
    /// <returns><see langword="true"/> when the key is known and the value is a whole number in its range.</returns>
    private static bool TryLimit(string key, string text, out int value)
    {
        if (!TryPositive(text, out value))
        {
            return false;
        }

        return key switch
        {
            CpuLimitKey => value <= MaxCpuLimit,
            CpuUnitsKey => value is >= MinCpuUnits and <= MaxCpuUnits,
            RateKey or DiskMBpsKey or DiskIopsKey or TrafficKey => value <= MaxRate,
            _ => false,
        };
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
