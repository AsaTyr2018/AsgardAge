using Asgard.Companion;

namespace AsgardLauncher;

internal sealed class ProjectPane : UserControl
{
    private readonly CompanionClient _api;
    private CompanionProject? _project;
    private DateTime _checked;
    private readonly Label _summary = new() { Dock=DockStyle.Fill, ForeColor=Color.Wheat, AutoSize=false, Font=new Font("Segoe UI",14) };
    private readonly ComboBox _status = new() { DropDownStyle=ComboBoxStyle.DropDownList,Width=170 };
    private readonly ComboBox _milestone = new() { DropDownStyle=ComboBoxStyle.DropDownList,Width=250 };
    private readonly TextBox _search = new() { Width=230,PlaceholderText="Aufgabe suchen …" };
    private readonly DataGridView _grid = new() { Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,MultiSelect=false,RowHeadersVisible=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,SelectionMode=DataGridViewSelectionMode.FullRowSelect,BackgroundColor=Color.FromArgb(12,27,34),BorderStyle=BorderStyle.None,EnableHeadersVisualStyles=false };
    private readonly TextBox _detail = new() { Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,BackColor=Color.FromArgb(21,45,52),ForeColor=Color.White,BorderStyle=BorderStyle.None };
    public ProjectPane(CompanionClient api)
    {
        _api=api;Dock=DockStyle.Fill;
        var layout=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,RowCount=4 };
        layout.RowStyles.Add(new(SizeType.Absolute,88));layout.RowStyles.Add(new(SizeType.Absolute,42));layout.RowStyles.Add(new(SizeType.Percent,100));layout.RowStyles.Add(new(SizeType.Absolute,155));
        layout.Controls.Add(_summary,0,0);
        var filters=new FlowLayoutPanel { Dock=DockStyle.Fill };_status.Items.AddRange(new[]{"Alle Status","Offen","In Arbeit","Testbereit","Erledigt"});_status.SelectedIndex=0;
        filters.Controls.AddRange([_status,_milestone,_search]);layout.Controls.Add(filters,0,1);
        foreach(var name in new[]{"Priorität","Meilenstein","Aufgabe","Status"})_grid.Columns.Add(name,name);
        _grid.Columns[2].FillWeight=230;_grid.RowTemplate.Height=42;
        _grid.ColumnHeadersHeight=42;_grid.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        _grid.DefaultCellStyle=new DataGridViewCellStyle { BackColor=Color.FromArgb(12,27,34),ForeColor=Color.White,SelectionBackColor=Color.FromArgb(44,75,79),SelectionForeColor=Color.White,Padding=new Padding(8) };
        _grid.ColumnHeadersDefaultCellStyle=new DataGridViewCellStyle { BackColor=Color.FromArgb(21,45,52),ForeColor=Color.Wheat,Padding=new Padding(8,0,0,0) };
        layout.Controls.Add(_grid,0,2);layout.Controls.Add(_detail,0,3);Controls.Add(layout);
        _status.SelectedIndexChanged+=(_,_)=>Apply();_milestone.SelectedIndexChanged+=(_,_)=>Apply();_search.TextChanged+=(_,_)=>Apply();
        _grid.SelectionChanged+=(_,_)=>{if(_grid.CurrentRow?.Tag is CompanionProjectTask t)_detail.Text=$"{t.Id} · {t.Title}\r\n{t.Detail}\r\n\r\nAbhängigkeiten: {(t.DependsOn.Length==0?"Keine":string.Join(", ",t.DependsOn))}\r\nValidierung: {t.Validation}";};
    }
    private void Apply()
    {
        if(_project is null)return;var selected=(_grid.CurrentRow?.Tag as CompanionProjectTask)?.Id;
        var completed=_project.Tasks.Count(t=>t.Status=="Erledigt");var ready=_project.Tasks.Count(t=>t.Status=="Testbereit");
        _summary.Text=$"Projekt Asgard · {_project.Version}\n{completed}/{_project.Tasks.Length} erledigt · {ready} zur Abnahme · Stand {_project.UpdatedAt.ToLocalTime():dd.MM.yyyy HH:mm}";
        _grid.Rows.Clear();
        foreach(var t in _project.Tasks.Where(t=>(_status.SelectedIndex==0||t.Status==_status.Text)&&(_milestone.SelectedIndex<=0||t.Milestone==_milestone.Text)&&t.Title.Contains(_search.Text,StringComparison.OrdinalIgnoreCase)))
        {var i=_grid.Rows.Add(t.Priority,t.Milestone,t.Title,t.Status);_grid.Rows[i].Tag=t;if(t.Status=="Testbereit")_grid.Rows[i].DefaultCellStyle.ForeColor=Color.Khaki;if(t.Status=="Erledigt")_grid.Rows[i].DefaultCellStyle.ForeColor=Color.LightGreen;if(t.Id==selected)_grid.CurrentCell=_grid.Rows[i].Cells[0];}
    }
    internal void Display(CompanionProject project)
    {
        _project=project;var selected=_milestone.Text;_milestone.Items.Clear();_milestone.Items.Add("Alle Meilensteine");foreach(var m in project.Tasks.Select(t=>t.Milestone).Distinct())_milestone.Items.Add(m);_milestone.SelectedIndex=Math.Max(0,_milestone.Items.IndexOf(selected));Apply();
    }
    public async Task RefreshLive()
    {if(DateTime.UtcNow-_checked<TimeSpan.FromSeconds(30))return;var project=await _api.Project();if(IsDisposed)return;Display(project);_checked=DateTime.UtcNow;}
}
