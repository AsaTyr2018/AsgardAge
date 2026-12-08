using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AsgardLauncher;

/// <summary>Presentation-only localization. Protocol keys and editable values stay unchanged.</summary>
internal static class UiText
{
    private static readonly Dictionary<string,string> German=Load();
    private static readonly Dictionary<string,string> English=German.GroupBy(x=>x.Value).ToDictionary(g=>g.Key,g=>g.First().Key);
    private static readonly List<WeakReference<Control>> Controls=[];
    private static readonly HashSet<Control> Attached=[];
    private static readonly Dictionary<Control,string> Sources=[];
    private static readonly Dictionary<DataGridViewColumn,string> Headers=[];
    private static readonly HashSet<ComboBox> StyledCombos=[];
    private static readonly List<(Regex Pattern,string Replacement)> ToEnglish=Patterns(true),ToGerman=Patterns(false);
    private static bool _applying;
    internal static string Language {get;private set;}="en";
    internal static CultureInfo Culture=>CultureInfo.GetCultureInfo(Language=="de"?"de-DE":"en-US");
    internal static void SetLanguage(string value)
    {
        Language=value=="de"?"de":"en";
        CultureInfo.CurrentCulture=Culture;CultureInfo.CurrentUICulture=Culture;
        foreach(var reference in Controls.ToArray())if(reference.TryGetTarget(out var control)&&!control.IsDisposed)Apply(control);
        foreach(var (column,text) in Headers.ToArray())if(column.DataGridView is {IsDisposed:false})column.HeaderText=T(text);
    }
    internal static string T(string value)
    {
        if(string.IsNullOrEmpty(value))return value;
        var source=Canonical(value);
        if(Language=="en")return source;
        if(German.TryGetValue(source,out var translated))return translated;
        return Replace(source,ToGerman);
    }
    internal static string F(FormattableString value)
    {
        var format=Language=="de"&&German.TryGetValue(value.Format,out var translated)?translated:value.Format;
        return string.Format(Culture,format,value.GetArguments());
    }
    internal static string Canonical(string value)=>English.TryGetValue(value,out var source)?source:Replace(value,ToEnglish);
    private static string Replace(string value,List<(Regex Pattern,string Replacement)> patterns)
    {
        foreach(var (pattern,replacement) in patterns)if(pattern.IsMatch(value))return pattern.Replace(value,replacement);
        return value;
    }
    private static Dictionary<string,string> Load()
    {
        using var stream=typeof(UiText).Assembly.GetManifestResourceStream("AsgardLauncher.Localization.de.json")!;
        return JsonSerializer.Deserialize<Dictionary<string,string>>(stream)??throw new InvalidDataException("Missing UI translations");
    }
    private static List<(Regex,string)> Patterns(bool inverse)
    {
        var result=new List<(Regex,string)>();
        foreach(var (english,german) in German.Where(x=>Regex.IsMatch(x.Key,@"\{\d+(?::[^}]+)?\}")))
        {
            var source=inverse?german:english;var target=inverse?english:german;
            var pattern="";var position=0;var seen=new HashSet<string>();
            foreach(Match match in Regex.Matches(source,@"\{(\d+)(?::[^}]+)?\}"))
            {
                pattern+=Regex.Escape(source[position..match.Index]);var group="p"+match.Groups[1].Value;
                pattern+=seen.Add(group)?"(?<"+group+">.*?)":"\\k<"+group+">";position=match.Index+match.Length;
            }
            pattern+=Regex.Escape(source[position..]);
            var replacement=Regex.Replace(target,@"\{(\d+)(?::[^}]+)?\}",m=>"${p"+m.Groups[1].Value+"}");
            result.Add((new Regex("\\A"+pattern+"\\z",RegexOptions.Singleline|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(50)),replacement));
        }
        return result;
    }
    internal static void Attach(Control root)
    {
        if(!Attached.Add(root))return;
        Controls.Add(new(root));
        if(root is TextBox text)text.PlaceholderText=T(text.PlaceholderText);
        else if(root is ComboBox combo)StyleCombo(combo);
        else if(root is ListBox list)
        {
            list.DrawMode=DrawMode.OwnerDrawFixed;list.ItemHeight=22;
            list.DrawItem+=(_,e)=>{if(e.Index<0)return;e.DrawBackground();TextRenderer.DrawText(e.Graphics,T(list.Items[e.Index]?.ToString()??""),list.Font,e.Bounds,e.ForeColor,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix);};
        }
        else if(root is not DataGridView && root is not NumericUpDown)
        {
            Sources[root]=Canonical(root.Text);
            root.TextChanged+=(_,_)=>{if(_applying)return;Sources[root]=Canonical(root.Text);Apply(root);};
        }
        if(root is DataGridView grid)
        {
            void Header(DataGridViewColumn column){Headers[column]=Canonical(column.HeaderText);column.HeaderText=T(Headers[column]);}
            foreach(DataGridViewColumn column in grid.Columns)Header(column);
            grid.ColumnAdded+=(_,e)=>Header(e.Column);
            grid.ColumnRemoved+=(_,e)=>Headers.Remove(e.Column);
            grid.CellFormatting+=(_,e)=>
            {
                if(e.Value is string value && grid.Columns[e.ColumnIndex].Name is "Category" or "Status" or "Binding" or "Race" or "Milestone")e.Value=T(value);
            };
        }
        root.ControlAdded+=(_,e)=>Attach(e.Control!);
        root.Disposed+=(_,_)=>{Attached.Remove(root);Sources.Remove(root);if(root is DataGridView grid)foreach(DataGridViewColumn column in grid.Columns)Headers.Remove(column);};
        foreach(Control child in root.Controls)Attach(child);
        Apply(root);
    }
    private static void Apply(Control control)
    {
        if(control.IsDisposed)return;
        var previous=_applying;_applying=true;
        try
        {
            if(Sources.TryGetValue(control,out var source)){var text=T(source);if(control.Text!=text)control.Text=text;}
            if(control is TextBox box)box.PlaceholderText=T(box.PlaceholderText);
            control.Invalidate();
        }
        finally{_applying=previous;}
    }
    internal static void StyleCombo(ComboBox combo)
    {
        if(!StyledCombos.Add(combo))return;
        combo.Disposed+=(_,_)=>StyledCombos.Remove(combo);
        combo.DrawMode=DrawMode.OwnerDrawFixed;combo.ItemHeight=24;
        combo.ForeColor=Color.FromArgb(12,27,34);combo.BackColor=Color.FromArgb(233,239,230);
        combo.DrawItem+=(_,e)=>{if(e.Index<0)return;e.DrawBackground();
            TextRenderer.DrawText(e.Graphics,T(combo.Items[e.Index]?.ToString()??""),combo.Font,e.Bounds,
                e.State.HasFlag(DrawItemState.Selected)?Color.White:combo.ForeColor,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);};
    }
}
