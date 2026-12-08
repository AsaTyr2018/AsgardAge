using Asgard.Companion;

namespace AsgardLauncher;

internal sealed class ProjectPane : UserControl
{
    private readonly CompanionClient _api;
    private CompanionProject? _project;
    private DateTime _checked;
    private bool _updating;
    private readonly Label _summary=new(){Dock=DockStyle.Fill,ForeColor=Color.Wheat,AutoSize=false,Font=new Font("Segoe UI",14)};
    private readonly ComboBox _status=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=180};
    private readonly ComboBox _milestone=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=280};
    private readonly TextBox _search=new(){Width=230,PlaceholderText="Search tasks …"};
    private readonly SmoothGrid _grid=new(){Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,MultiSelect=false,RowHeadersVisible=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,SelectionMode=DataGridViewSelectionMode.FullRowSelect,BackgroundColor=Color.FromArgb(12,27,34),BorderStyle=BorderStyle.None,EnableHeadersVisualStyles=false};
    private readonly TextBox _detail=new(){Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,BackColor=Color.FromArgb(21,45,52),ForeColor=Color.White,BorderStyle=BorderStyle.None};
    private sealed record StatusChoice(string Code,string Label){public override string ToString()=>Label;}
    private sealed record MilestoneChoice(string Key,string Label){public override string ToString()=>Label;}
    public ProjectPane(CompanionClient api)
    {
        _api=api;Dock=DockStyle.Fill;
        var layout=new SmoothTable{Dock=DockStyle.Fill,ColumnCount=1,RowCount=4};
        layout.RowStyles.Add(new(SizeType.Absolute,88));layout.RowStyles.Add(new(SizeType.Absolute,42));layout.RowStyles.Add(new(SizeType.Percent,100));layout.RowStyles.Add(new(SizeType.Absolute,155));
        layout.Controls.Add(_summary,0,0);
        var filters=new SmoothFlow{Dock=DockStyle.Fill};
        _status.Items.AddRange(new[]{new StatusChoice("","All statuses"),new("Offen","Open"),new("In Arbeit","In progress"),new("Testbereit","Ready for acceptance"),new("Erledigt","Completed")});_status.SelectedIndex=0;
        filters.Controls.AddRange([_status,_milestone,_search]);layout.Controls.Add(filters,0,1);
        foreach(var name in new[]{"Priority","Milestone","Task","Status"})_grid.Columns.Add(name,name);
        _grid.Columns[0].FillWeight=45;_grid.Columns[1].FillWeight=170;_grid.Columns[2].FillWeight=300;_grid.Columns[3].FillWeight=100;
        _grid.RowTemplate.Height=42;_grid.ColumnHeadersHeight=42;_grid.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        _grid.DefaultCellStyle=new(){BackColor=Color.FromArgb(12,27,34),ForeColor=Color.White,SelectionBackColor=Color.FromArgb(44,75,79),SelectionForeColor=Color.White,Padding=new Padding(8)};
        _grid.ColumnHeadersDefaultCellStyle=new(){BackColor=Color.FromArgb(21,45,52),ForeColor=Color.Wheat,Padding=new Padding(8,0,0,0)};
        layout.Controls.Add(_grid,0,2);layout.Controls.Add(_detail,0,3);Controls.Add(layout);
        _status.SelectedIndexChanged+=(_,_)=>Apply();_milestone.SelectedIndexChanged+=(_,_)=>Apply();_search.TextChanged+=(_,_)=>Apply();
        _grid.SelectionChanged+=(_,_)=>{if(!_updating)Detail();};
    }
    private void Detail()
    {
        if(_grid.CurrentRow?.Tag is not CompanionProjectTask task){_detail.Clear();return;}
        _detail.Text=$"{task.Id} · {task.Title}\r\n{task.Detail}\r\n\r\n{UiText.T("Dependencies")}: {(task.DependsOn.Length==0?UiText.T("None"):string.Join(", ",task.DependsOn))}\r\n{UiText.T("Validation")}: {task.Validation}";
    }
    private void Apply()
    {
        if(_project is null||_updating)return;
        var selected=(_grid.CurrentRow?.Tag as CompanionProjectTask)?.Id;var scroll=_grid.FirstDisplayedScrollingRowIndex;
        var completed=_project.Tasks.Count(t=>t.Status=="Erledigt");var ready=_project.Tasks.Count(t=>t.Status=="Testbereit");
        _summary.Text=UiText.F($"Project Asgard · {_project.Version}\n{completed}/{_project.Tasks.Length} completed · {ready} ready for acceptance · Updated {_project.UpdatedAt.ToLocalTime():g}");
        var status=(_status.SelectedItem as StatusChoice)?.Code??"";var milestone=_milestone.SelectedItem as MilestoneChoice;
        var rows=_project.Tasks.Where(t=>(status==""||t.Status==status)&&(milestone is null||milestone.Key==""||t.Milestone==milestone.Label)&&
            (t.Title.Contains(_search.Text,StringComparison.OrdinalIgnoreCase)||t.Id.Contains(_search.Text,StringComparison.OrdinalIgnoreCase))).ToArray();
        var same=_grid.Rows.Count==rows.Length&&rows.Select((t,i)=>(_grid.Rows[i].Tag as CompanionProjectTask)?.Id==t.Id).All(x=>x);
        _updating=true;_grid.BeginUpdate();
        try
        {
            if(!same)_grid.Rows.Clear();
            for(var i=0;i<rows.Length;i++)
            {
                var task=rows[i];var values=new object[]{task.Priority,task.Milestone,task.Title,task.Status};
                if(!same)_grid.Rows.Add(values);else for(var j=0;j<values.Length;j++)if(!Equals(_grid.Rows[i].Cells[j].Value,values[j]))_grid.Rows[i].Cells[j].Value=values[j];
                _grid.Rows[i].Tag=task;_grid.Rows[i].DefaultCellStyle.ForeColor=task.Status=="Testbereit"?Color.Khaki:task.Status=="Erledigt"?Color.LightGreen:Color.White;
                if(!same&&task.Id==selected)_grid.CurrentCell=_grid.Rows[i].Cells[0];
            }
            if(!same&&scroll>=0&&scroll<_grid.Rows.Count)_grid.FirstDisplayedScrollingRowIndex=scroll;
        }
        finally{_grid.EndUpdate();_updating=false;}
        Detail();
    }
    internal void Display(CompanionProject project)
    {
        _project=project;var selected=(_milestone.SelectedItem as MilestoneChoice)?.Key;_updating=true;
        try
        {
            _milestone.Items.Clear();_milestone.Items.Add(new MilestoneChoice("","All milestones"));
            foreach(var group in project.Tasks.GroupBy(t=>t.Milestone))_milestone.Items.Add(new MilestoneChoice(string.Join("|",group.Select(t=>t.Id).Order()),group.Key));
            var index=_milestone.Items.Cast<MilestoneChoice>().ToList().FindIndex(x=>x.Key==selected);_milestone.SelectedIndex=Math.Max(0,index);
        }
        finally{_updating=false;}
        Apply();
    }
    internal void ReloadLanguage()=>_checked=DateTime.MinValue;
    public async Task RefreshLive()
    {
        if(DateTime.UtcNow-_checked<TimeSpan.FromSeconds(30))return;
        var language=UiText.Language;var project=await _api.Project();
        if(IsDisposed||UiText.Language!=language)return;
        Display(project);_checked=DateTime.UtcNow;
    }
}
