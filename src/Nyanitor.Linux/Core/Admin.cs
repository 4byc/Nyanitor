namespace PCHealth.Core;

/// <summary>What only an administrator may read: SMART data and the system journal.</summary>
public record AdminData(IReadOnlyDictionary<string, string> Smart, string? Journal);

/// <summary>
/// Asks for admin rights once, for one fixed script that only reads. The app itself never runs as root. The script takes
/// drive names and days as arguments, not as text inside it, and only programs from the system folders are used.
/// </summary>
public static class Admin
{
    const string Mark = "==nyanitor==";

    public static readonly string Script = """
        PATH=/usr/sbin:/usr/bin:/sbin:/bin; export PATH; LC_ALL=C.UTF-8; export LC_ALL
        days=$1; shift
        for d in "$@"; do echo "==nyanitor== $d"; smartctl --json=c -a "/dev/$d" 2>/dev/null; echo; done
        echo "==nyanitor== journal"
        journalctl --since "-${days} days" -p warning -o json --output-fields=MESSAGE,_TRANSPORT,SYSLOG_IDENTIFIER -n 20000 --no-pager -q 2>/dev/null
        """.ReplaceLineEndings("\n"); // sh doesn't understand Windows line ends

    public enum Answer { Done, Refused, NoProgram, Failed }

    public static (Answer Answer, AdminData? Data) Ask(int days, IEnumerable<string> drives)
    {
        var names = drives.Where(d => Drives.SafeName().IsMatch(d)).ToArray();
        var o = Sys.Run("pkexec", ["/bin/sh", "-c", Script, "nyanitor", Math.Clamp(days, 1, 365).ToString(System.Globalization.CultureInfo.InvariantCulture), .. names], 180_000);
        if (o is null) return (Answer.NoProgram, null);
        // 126: the password window was closed; 127: not allowed or no password window
        if (o.Exit is 126 or 127) return (Answer.Refused, null);
        return o.Text.Contains(Mark) ? (Answer.Done, Parse(o.Text)) : (Answer.Failed, null);
    }

    public static AdminData Parse(string text)
    {
        var smart = new Dictionary<string, string>();
        string? journal = null;
        foreach (var part in ("\n" + text).Split("\n" + Mark + " ").Skip(1))
        {
            int end = part.IndexOf('\n');
            string name = (end < 0 ? part : part[..end]).Trim(), body = end < 0 ? "" : part[(end + 1)..].Trim();
            if (name == "journal") journal = body;
            else if (Drives.SafeName().IsMatch(name)) smart[name] = body;
        }
        return new AdminData(smart, journal);
    }
}
