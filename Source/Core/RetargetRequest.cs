namespace LinkShelf.Core;

// A one-shot, narrowly scoped request. Pass the original reparse bytes,
// not a temporary script, executable, journal path or generic command.
internal sealed class RetargetRequest
{
    internal const string Switch = "--retarget-elevated";
    internal string Path { get; }
    internal string Target { get; }
    readonly byte[] expected;

    RetargetRequest(string path, string target, byte[] raw)
    {
        if (!Paths.IsLocalDrive(path) || path.Length <= 3 ||
            !System.IO.Path.IsPathFullyQualified(path) ||
            !System.IO.Path.GetFullPath(path).Equals(path, StringComparison.OrdinalIgnoreCase) ||
            path.IndexOf(':', 2) >= 0 || raw.Length < 16 || raw.Length > 16384 ||
            !System.IO.Path.IsPathFullyQualified(target))
            throw new IOException(L.T("修改指向请求无效。"));
        var snapshot=Reparse.Parse(path,raw);
        if (!snapshot.Editable)
            throw new IOException(L.T("此项目不可修改。"));
        Path=path; Target=target; expected=(byte[])raw.Clone();
    }

    internal static RetargetRequest FromRow(LinkRow row, string target)
    {
        if(!row.Editable || row.IsSystem) throw new IOException(L.T("此项目不可修改。"));
        return new(row.Path,target,row.Raw);
    }

    internal string[] Arguments() => [Switch,Path,Target,Convert.ToBase64String(expected)];

    internal static RetargetRequest Parse(string[] args)
    {
        if(args.Length!=4 || args[0]!=Switch || args[3].Length>21848)
            throw new IOException(L.T("修改指向请求无效。"));
        return new(args[1],args[2],Convert.FromBase64String(args[3]));
    }

    internal void Execute()
    {
        // Read again in the executing process, including actual attributes.
        // Retarget also compares the snapshot against the opened write handle.
        var current=Reparse.Read(Path);
        if (!current.Editable || current.IsSystem) throw new IOException(L.T("此项目不可修改。"));
        if (!current.Raw.SequenceEqual(expected))
            throw new IOException(L.T("链接已被其他程序修改，请刷新后重试。"));
        Reparse.Retarget(current,Target);
    }
}
