using System.Text.Json;

namespace PCHealth.Core;

/// <summary>What smartctl said about one drive, in the terms of the drive pages.</summary>
public record SmartData(string Model, string Serial, bool IsNvme, bool? Passed, int? Life, int? Temperature, ulong Hours, ulong Cycles,
                        ulong? WrittenGB, ulong? ReadGB, bool ThresholdReached, IReadOnlyDictionary<DriveHealth.Counter, ulong> Counters, ulong? CableErrors, IReadOnlyList<SmartRow> Rows);

/// <summary>Reads the JSON of "smartctl --json -a". Null when the drive has no SMART data (most USB sticks).</summary>
public static class Smart
{
    const double GiB = 1024d * 1024 * 1024;

    public static SmartData? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            string model = (Get(root, "model_name")?.GetString() ?? "").Trim(), serial = Get(root, "serial_number")?.GetString() ?? "";
            bool? passed = Get(root, "smart_status", "passed") is { ValueKind: JsonValueKind.True or JsonValueKind.False } p ? p.GetBoolean() : null;
            int? temperature = Num(root, "temperature", "current") is ulong t and > 0 and < 150 ? (int)t : null;
            ulong hours = Num(root, "power_on_time", "hours") ?? 0, cycles = Num(root, "power_cycle_count") ?? 0;
            var counters = new Dictionary<DriveHealth.Counter, ulong>();
            var rows = new List<SmartRow>();

            if (Get(root, "nvme_smart_health_information_log") is { ValueKind: JsonValueKind.Object } n)
            {
                if (Num(n, "critical_warning") is ulong cw) counters[DriveHealth.Counter.CriticalWarning] = cw;
                if (Num(n, "media_errors") is ulong me) counters[DriveHealth.Counter.MediaErrors] = me;
                foreach (var x in n.EnumerateObject())
                    if (x.Value.ValueKind == JsonValueKind.Number && x.Value.TryGetUInt64(out var v)) rows.Add(new SmartRow("–", Words(x.Name), null, null, null, v));
                // A used-up drive may say more than 100
                int? left = Num(n, "percentage_used") is ulong used ? (int)(100 - Math.Min(100, used)) : null;
                return new SmartData(model, serial, true, passed, left, temperature, hours, cycles,
                                     Units(Num(n, "data_units_written")), Units(Num(n, "data_units_read")), passed == false, counters, null, rows);
            }

            if (Get(root, "ata_smart_attributes", "table") is not { ValueKind: JsonValueKind.Array } table) return null;
            ulong block = Num(root, "logical_block_size") ?? 512;
            int? life = null;
            ulong? written = null, read = null, cable = null;
            bool threshold = false;
            foreach (var a in table.EnumerateArray())
            {
                int id = (int)(Num(a, "id") ?? 0), value = (int)(Num(a, "value") ?? 0), worst = (int)(Num(a, "worst") ?? 0), limit = (int)(Num(a, "thresh") ?? 0);
                string name = Get(a, "name")?.GetString() ?? $"Attribute {id}";
                ulong raw = (Num(a, "raw", "value") ?? 0) & 0xFFFF_FFFF_FFFF;
                bool failed = limit > 0 && value > 0 && value <= limit;
                threshold |= failed;
                rows.Add(new SmartRow($"{id:X2}", name.Replace('_', ' '), value, worst, limit, raw, failed ? Level.Bad : null));
                DriveHealth.Counter? counter = id switch
                {
                    5 => DriveHealth.Counter.Reallocated, 196 => DriveHealth.Counter.ReallocationEvents, 197 => DriveHealth.Counter.Pending,
                    198 => DriveHealth.Counter.Offline, 187 => DriveHealth.Counter.Uncorrectable,
                    171 => DriveHealth.Counter.ProgramFail, 172 => DriveHealth.Counter.EraseFail, _ => null,
                };
                if (counter is { } c) counters[c] = raw;
                if (id == 199) cable = raw;
                if (IsLife(name) && value is > 0 and <= 100) life ??= value;
                if (id == 241) written = Size(name, raw, block);
                if (id == 242) read = Size(name, raw, block);
            }
            if (Num(root, "endurance_used", "current_percent") is ulong e) life = (int)(100 - Math.Min(100, e));
            return new SmartData(model, serial, false, passed, life, temperature, hours, cycles, written, read, threshold || passed == false, counters, cable, rows);
        }
        catch (JsonException) { return null; }
    }

    static bool IsLife(string name) => name is "SSD_Life_Left" or "Percent_Lifetime_Remain" or "Media_Wearout_Indicator" or "Wear_Leveling_Count"
        or "Remaining_Lifetime_Perc" or "Percent_Life_Remaining";

    // The maker decides what attribute 241 counts; smartctl puts it in the name
    static ulong? Size(string name, ulong raw, ulong block) => raw == 0 ? null
        : name.EndsWith("GiB") || name.EndsWith("_GB") ? raw
        : name.EndsWith("32MiB") ? raw / 32
        : name.Contains("LBA") ? (ulong)(raw * (double)block / GiB)
        : null;

    // NVMe counts in thousands of 512-byte blocks
    static ulong? Units(ulong? units) => units is ulong u and > 0 ? (ulong)(u * 512_000d / GiB) : null;

    static string Words(string key) => char.ToUpperInvariant(key[0]) + key[1..].Replace('_', ' ');

    static JsonElement? Get(JsonElement at, params string[] path)
    {
        foreach (var key in path)
            if (at.ValueKind != JsonValueKind.Object || !at.TryGetProperty(key, out at)) return null;
        return at;
    }

    static ulong? Num(JsonElement at, params string[] path) =>
        Get(at, path) is { ValueKind: JsonValueKind.Number } v && v.TryGetDouble(out var d) && d >= 0 ? v.TryGetUInt64(out var u) ? u : (ulong)d : null;
}
