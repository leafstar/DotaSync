// Dota 设置同步 —— Valve KeyValues text (KV1), the way Dota writes its settings files: read, compare leaf by leaf,
// change, and write back in Dota's own layout (byte-for-byte the same as Dota's when nothing changed).
// No escape sequences: Dota writes a backslash key as "\" and that is how it has to stay.
using System;
using System.Collections.Generic;
using System.Text;

class KvNode
{
    public string Key, Value;       // a leaf has a Value
    public List<KvNode> Children;   // a block has Children
    public bool IsBlock { get { return Children != null; } }
    public static KvNode Leaf(string k, string v) { return new KvNode { Key = k, Value = v }; }
    public static KvNode Block(string k) { return new KvNode { Key = k, Children = new List<KvNode>() }; }
}

static class Kv
{
    public const char Sep = '\u001f';  // between the parts of a path
    public const char Nth = '\u001e';  // "Key" + Nth + "2": the second "Key" among its siblings

    public static List<KvNode> Parse(string s)
    {
        int i = s.Length > 0 && s[0] == '\uFEFF' ? 1 : 0;
        return List(s, ref i, false);
    }

    static List<KvNode> List(string s, ref int i, bool inBlock)
    {
        var list = new List<KvNode>();
        string tok; bool quoted;
        while (Next(s, ref i, out tok, out quoted))
        {
            if (!quoted && tok == "}") { if (inBlock) return list; throw new FormatException("多了一个 }"); }
            if (!quoted && tok == "{") throw new FormatException("这里不该有 {");
            string val; bool q2;
            if (!Next(s, ref i, out val, out q2)) throw new FormatException("\"" + tok + "\" 后面缺了值");
            if (!q2 && val == "{") { var b = KvNode.Block(tok); b.Children = List(s, ref i, true); list.Add(b); }
            else if (!q2 && val == "}") throw new FormatException("\"" + tok + "\" 后面缺了值");
            else list.Add(KvNode.Leaf(tok, val));
        }
        if (inBlock) throw new FormatException("文件不完整：少了 }");
        return list;
    }

    // "quoted" (taken as is up to the next quote), { , }, or a bare word; // comments are skipped
    static bool Next(string s, ref int i, out string tok, out bool quoted)
    {
        tok = null; quoted = false;
        while (i < s.Length)
        {
            char c = s[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }
            if (c == '/' && i + 1 < s.Length && s[i + 1] == '/') { while (i < s.Length && s[i] != '\n') i++; continue; }
            if (c == '"')
            {
                int end = s.IndexOf('"', i + 1);
                if (end < 0) throw new FormatException("引号没有配对");
                tok = s.Substring(i + 1, end - i - 1); quoted = true; i = end + 1;
                return true;
            }
            if (c == '{' || c == '}') { tok = c.ToString(); i++; return true; }
            int st = i;
            while (i < s.Length && !char.IsWhiteSpace(s[i]) && s[i] != '"' && s[i] != '{' && s[i] != '}') i++;
            tok = s.Substring(st, i - st);
            return true;
        }
        return false;
    }

    // Dota's layout: tab indents, two tabs between key and value, braces on their own lines
    public static string Write(List<KvNode> nodes, string nl)
    {
        var sb = new StringBuilder();
        foreach (var n in nodes) Write(sb, n, 0, nl);
        return sb.ToString();
    }

    static void Write(StringBuilder sb, KvNode n, int depth, string nl)
    {
        string ind = new string('\t', depth);
        if (n.IsBlock)
        {
            sb.Append(ind).Append('"').Append(n.Key).Append('"').Append(nl);
            sb.Append(ind).Append('{').Append(nl);
            foreach (var c in n.Children) Write(sb, c, depth + 1, nl);
            sb.Append(ind).Append('}').Append(nl);
        }
        else sb.Append(ind).Append('"').Append(n.Key).Append("\"\t\t\"").Append(n.Value).Append('"').Append(nl);
    }

    // every leaf with its path, in file order
    public static List<KeyValuePair<string, string>> Leaves(List<KvNode> nodes)
    {
        var list = new List<KeyValuePair<string, string>>();
        Leaves(nodes, "", list);
        return list;
    }

    static void Leaves(List<KvNode> nodes, string prefix, List<KeyValuePair<string, string>> list)
    {
        var seen = new Dictionary<string, int>();
        foreach (var n in nodes)
        {
            int k; seen.TryGetValue(n.Key, out k); seen[n.Key] = ++k;
            string seg = k == 1 ? n.Key : n.Key + Nth + k;
            string path = prefix.Length == 0 ? seg : prefix + Sep + seg;
            if (n.IsBlock) Leaves(n.Children, path, list);
            else list.Add(new KeyValuePair<string, string>(path, n.Value));
        }
    }

    // sets the leaf at path; value null removes it (and any block that leaves empty). Missing blocks are made on the way.
    public static void Set(List<KvNode> nodes, string path, string value)
    {
        Set(nodes, path.Split(Sep), 0, value);
    }

    static void Set(List<KvNode> list, string[] segs, int d, string value)
    {
        string key = segs[d]; int nth = 1;
        int cut = key.IndexOf(Nth);
        if (cut >= 0) { nth = int.Parse(key.Substring(cut + 1)); key = key.Substring(0, cut); }
        bool last = d == segs.Length - 1;
        int idx = -1, seen = 0, lastSame = -1;
        for (int j = 0; j < list.Count; j++)
            if (list[j].Key == key) { seen++; lastSame = j; if (seen == nth) { idx = j; break; } }
        if (idx >= 0 && list[idx].IsBlock == last) idx = -1;  // a leaf where a block should be, or the other way round

        if (last)
        {
            if (value == null) { if (idx >= 0) list.RemoveAt(idx); return; }
            if (idx >= 0) { list[idx].Value = value; return; }
            list.Insert(lastSame >= 0 ? lastSame + 1 : list.Count, KvNode.Leaf(key, value));
            return;
        }
        KvNode child;
        if (idx >= 0) child = list[idx];
        else
        {
            if (value == null) return;  // nothing there to remove
            child = KvNode.Block(key);
            list.Insert(lastSame >= 0 ? lastSame + 1 : list.Count, child);
        }
        Set(child.Children, segs, d + 1, value);
        if (value == null && child.Children.Count == 0) list.Remove(child);
    }
}
