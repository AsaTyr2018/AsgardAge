using System.Drawing.Drawing2D;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Asgard.Companion;

namespace AsgardLauncher;

/// <summary>Account-owned roster and read-only character sheets. Never loads a gameplay character.</summary>
internal sealed class CharactersPane : UserControl
{
    private static readonly Color Ink=Color.FromArgb(12,27,34),Surface=Color.FromArgb(21,45,52),Gold=Color.FromArgb(222,191,131),Muted=Color.FromArgb(151,178,181);
    private readonly CompanionClient _api;
    private readonly Action<Exception> _error;
    private readonly Action<uint> _openItem;
    private readonly bool _preview;
    private readonly string _portraitScope;
    private readonly SmoothPanel _content=new(){Dock=DockStyle.Fill};
    private readonly Label _heading=TextLabel("Your adventurers",24,Gold);
    private readonly Label _state=TextLabel("Choose a character to inspect equipment and attributes.",10,Muted);
    private readonly Button _back=ActionButton("← All characters");
    private readonly CancellationTokenSource _lifetime=new();
    private readonly Dictionary<uint,Image> _icons=[];
    private readonly SemaphoreSlim _iconGate=new(4);
    private CompanionCharacter[] _roster=[];
    private CompanionCharacterDetail? _detail;
    private uint? _selected;
    private int _generation;
    private bool _loading;
    private string _snapshot="";
    private CharacterSheet? _sheet;
    private readonly ToolTip _tip=new();
    internal CharactersPane(CompanionClient api,Action<Exception> error,Action<uint> openItem,string username,bool preview=false)
    {
        _api=api;_error=error;_openItem=openItem;_preview=preview;
        _portraitScope=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(username.ToLowerInvariant())))[..24];
        Dock=DockStyle.Fill;BackColor=Ink;DoubleBuffered=true;
        var root=new SmoothTable{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Margin=Padding.Empty};
        root.ColumnStyles.Add(new(SizeType.Percent,100));root.RowStyles.Add(new(SizeType.Absolute,48));root.RowStyles.Add(new(SizeType.Absolute,42));root.RowStyles.Add(new(SizeType.Percent,100));
        var top=new SmoothPanel{Dock=DockStyle.Fill};_heading.Dock=DockStyle.Fill;_back.Dock=DockStyle.Right;_back.Width=175;_back.Visible=false;
        top.Controls.Add(_heading);top.Controls.Add(_back);root.Controls.Add(top,0,0);_state.Dock=DockStyle.Fill;root.Controls.Add(_state,0,1);root.Controls.Add(_content,0,2);Controls.Add(root);
        _back.Click+=(_,_)=>{_generation++;_selected=null;_detail=null;_snapshot="";ShowRoster();};
    }
    internal void Display(CompanionCharacter[] characters)
    {
        var changed=!_roster.SequenceEqual(characters);_roster=characters;
        if(_selected is {} selected&&!characters.Any(c=>c.Id==selected)){_generation++;_selected=null;_detail=null;_snapshot="";}
        if(_selected is null&&(changed||_content.Controls.Count==0))ShowRoster();
    }
    private static void Clear(Control control){foreach(Control child in control.Controls.Cast<Control>().ToArray())child.Dispose();control.Controls.Clear();}
    private void ShowRoster()
    {
        _sheet=null;_back.Visible=false;_heading.Text="Your adventurers";
        _state.Text=_roster.Length==0?"No characters on this account.":"Choose a character to inspect equipment and attributes.";
        Clear(_content);
        var cards=new SmoothFlow{Dock=DockStyle.Fill,AutoScroll=true,Padding=new Padding(0,8,0,0)};
        foreach(var character in _roster)
        {
            var card=new CharacterCard(character){Size=new Size(292,208),Margin=new Padding(0,0,18,18),Cursor=Cursors.Hand,TabStop=true,AccessibleName=character.Name,AccessibleRole=AccessibleRole.PushButton};
            card.Portrait=ReadPortrait(character.Id);card.Click+=async(_,_)=>await Select(character.Id);
            card.KeyDown+=async(_,e)=>{if(e.KeyCode is Keys.Enter or Keys.Space){e.SuppressKeyPress=true;await Select(character.Id);}};
            cards.Controls.Add(card);
        }
        _content.Controls.Add(cards);
    }
    private async Task Select(uint id)
    {
        _selected=id;_generation++;_snapshot="";_heading.Text=_roster.First(c=>c.Id==id).Name;_back.Visible=true;
        _state.Text="Loading character sheet …";
        Clear(_content);_sheet=null;
        await RefreshLive();
    }
    internal async Task RefreshLive()
    {
        if(_preview||_selected is not {} id||_loading)return;
        _loading=true;var generation=_generation;
        try
        {
            var detail=await _api.Character(id,_lifetime.Token);
            if(IsDisposed||generation!=_generation)return;
            ShowDetail(detail);
        }
        catch(Exception ex) when(ex is HttpRequestException or TaskCanceledException or InvalidOperationException or UnauthorizedAccessException)
        {if(!IsDisposed&&generation==_generation){_state.Text="Character sheet unavailable. Retrying on the next refresh.";_error(ex);}}
        finally{_loading=false;}
    }
    internal void PreviewDetail(CompanionCharacterDetail detail,string? iconDirectory=null)
    {
        if(iconDirectory is not null)foreach(var id in detail.Equipment.Select(e=>e.IconId).Where(id=>id>0).Distinct())
        {
            var path=Path.Combine(iconDirectory,id+".png");
            if(!_icons.ContainsKey(id)&&File.Exists(path)){using var icon=Image.FromFile(path);_icons[id]=new Bitmap(icon);}
        }
        _selected=detail.Character.Id;ShowDetail(detail);
    }
    private void ShowDetail(CompanionCharacterDetail detail)
    {
        _detail=detail;_selected=detail.Character.Id;_back.Visible=true;_heading.Text=detail.Character.Name;
        _state.Text=detail.Character.Online?"Live character · Equipment and attributes refresh automatically.":"Offline character · Saved equipment and values. Combat attributes are available while online.";
        var snapshot=JsonSerializer.Serialize(detail with{CheckedAt=default});
        if(_snapshot==snapshot)return;_snapshot=snapshot;
        // Keep the sheet and its scroll position during polls; only repaint changed values.
        if(_sheet is not null){_sheet.Detail=detail;_sheet.Invalidate();_ = LoadIcons(_sheet,detail);return;}
        Clear(_content);
        var scroll=new SmoothPanel{Dock=DockStyle.Fill,AutoScroll=true};
        var sheet=new CharacterSheet(detail,_icons){Dock=DockStyle.Top,Height=850,Portrait=ReadPortrait(detail.Character.Id)};
        _sheet=sheet;sheet.ItemPicked+=_openItem;
        var portrait=ActionButton("Use a character screenshot");portrait.AutoSize=true;portrait.Width=245;portrait.Location=new Point(18,640);sheet.Controls.Add(portrait);
        portrait.Click+=(_,_)=>ChoosePortrait(sheet);
        scroll.Controls.Add(sheet);_content.Controls.Add(scroll);_ = LoadIcons(sheet,detail);
    }
    private async Task LoadIcons(CharacterSheet sheet,CompanionCharacterDetail detail)
    {
        if(_preview)return;
        try
        {
            await Task.WhenAll(detail.Equipment.Select(e=>e.IconId).Where(id=>id>0).Distinct().Select(async id=>
            {
                await _iconGate.WaitAsync(_lifetime.Token);
                try
                {
                    if(IsDisposed||_icons.ContainsKey(id))return;
                    var image=await _api.Icon(id);if(image is null)return;
                    if(IsDisposed){image.Dispose();return;}_icons[id]=image;
                }
                finally{_iconGate.Release();}
            }));
            if(!sheet.IsDisposed)sheet.Invalidate();
        }
        catch(OperationCanceledException){}
        catch(Exception ex) when(ex is HttpRequestException or UnauthorizedAccessException){if(!IsDisposed)_error(ex);}
    }
    private string PortraitPath(uint id)=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AsgardCompanion","Portraits",_portraitScope,id+".png");
    private Image? ReadPortrait(uint id)
    {
        if(_preview)return null;
        try{var path=PortraitPath(id);if(!File.Exists(path))return null;using var image=Image.FromFile(path);return new Bitmap(image);}
        catch(Exception ex) when(ex is IOException or ArgumentException or OutOfMemoryException){return null;}
    }
    private void ChoosePortrait(CharacterSheet sheet)
    {
        using var picker=new OpenFileDialog{Title=UiText.T("Choose a character screenshot"),Filter="Images|*.png;*.jpg;*.jpeg;*.bmp",CheckFileExists=true};
        if(picker.ShowDialog(this)!=DialogResult.OK)return;
        try
        {
            if(new FileInfo(picker.FileName).Length>25*1024*1024)throw new IOException("Choose an image smaller than 25 MB.");
            using var source=Image.FromFile(picker.FileName);var scale=Math.Min(1,1200d/Math.Max(source.Width,source.Height));
            using var sized=new Bitmap(source,new Size(Math.Max(1,(int)(source.Width*scale)),Math.Max(1,(int)(source.Height*scale))));
            var path=PortraitPath(sheet.Detail.Character.Id);Directory.CreateDirectory(Path.GetDirectoryName(path)!);sized.Save(path,System.Drawing.Imaging.ImageFormat.Png);
            sheet.Portrait?.Dispose();sheet.Portrait=new Bitmap(sized);sheet.Invalidate();
        }
        catch(Exception ex) when(ex is IOException or ArgumentException or OutOfMemoryException or System.Runtime.InteropServices.ExternalException){_error(ex);}
    }
    internal void ReloadLanguage(){_snapshot="";if(_detail is {} detail)ShowDetail(detail);else ShowRoster();}
    private static Label TextLabel(string text,float size,Color color)=>new(){Text=text,AutoSize=true,ForeColor=color,Font=new Font(size>=20?"Georgia":"Segoe UI",size),Margin=Padding.Empty};
    private static Button ActionButton(string text)=>new(){Text=text,Height=34,FlatStyle=FlatStyle.Flat,ForeColor=Gold,BackColor=Surface,UseMnemonic=false,Cursor=Cursors.Hand};
    protected override void Dispose(bool disposing)
    {
        if(disposing){_lifetime.Cancel();_tip.Dispose();foreach(var icon in _icons.Values)icon.Dispose();_icons.Clear();}
        base.Dispose(disposing);
    }

    private sealed class CharacterCard:Control
    {
        private readonly CompanionCharacter character;
        internal CharacterCard(CompanionCharacter value){character=value;DoubleBuffered=true;ResizeRedraw=true;}
        internal Image? Portrait;
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            using var gradient=new LinearGradientBrush(ClientRectangle,Color.FromArgb(35,65,66),Ink,35f);g.FillRectangle(gradient,ClientRectangle);
            if(Portrait is not null){DrawCover(g,Portrait,new Rectangle(145,0,Width-145,Height));using var veil=new SolidBrush(Color.FromArgb(120,12,27,34));g.FillRectangle(veil,145,0,Width-145,Height);}
            using var edge=new Pen(Focused?Color.White:Gold,1);g.DrawRectangle(edge,0,0,Width-1,Height-1);
            using var title=new Font("Georgia",21,FontStyle.Bold);using var small=new Font("Segoe UI",10);
            TextRenderer.DrawText(g,character.Name,title,new Rectangle(18,27,Width-36,40),Gold,TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g,UiText.F($"Level {character.Level} · {RaceName(character.Race)}"),small,new Rectangle(20,77,Width-40,25),Color.White);
            TextRenderer.DrawText(g,character.Abilities.Replace(" / "," · "),small,new Rectangle(20,111,Width-40,47),Muted,TextFormatFlags.WordBreak);
            TextRenderer.DrawText(g,UiText.T(character.Online?"● Online":"○ Offline"),small,new Point(20,173),character.Online?Color.LightGreen:Muted);
            TextRenderer.DrawText(g,"›",title,new Point(Width-40,165),Gold);
        }
        protected override void Dispose(bool disposing){if(disposing)Portrait?.Dispose();base.Dispose(disposing);}
        protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
        protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
    }
    private static void DrawCover(Graphics g,Image image,Rectangle rect)
    {
        var scale=Math.Max((float)rect.Width/image.Width,(float)rect.Height/image.Height);var w=rect.Width/scale;var h=rect.Height/scale;
        g.DrawImage(image,rect,new RectangleF((image.Width-w)/2,(image.Height-h)/2,w,h),GraphicsUnit.Pixel);
    }
    private static string RaceName(string race)=>race=="Ferre"?"Firran":race;
    private sealed class CharacterSheet:Control
    {
        private readonly Dictionary<uint,Image> icons;
        internal CharacterSheet(CompanionCharacterDetail detail,Dictionary<uint,Image> images)
        {Detail=detail;icons=images;DoubleBuffered=true;ResizeRedraw=true;BackColor=Ink;}
        internal CompanionCharacterDetail Detail;
        internal Image? Portrait;
        internal event Action<uint>? ItemPicked;
        private readonly List<(Rectangle Bounds,uint Id)> _hits=[];
        private readonly ToolTip _equipmentTip=new();
        private string _lastTip="";
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);var hit=_hits.FirstOrDefault(h=>h.Bounds.Contains(e.Location));
            var item=Detail.Equipment.FirstOrDefault(i=>i.ItemId==hit.Id);
            var text=item is null?"":$"{UiText.T(SlotName(item.Slot))} · {item.Name}\n{UiText.F($"Grade {item.Grade} · Required level {item.RequiredLevel}")}\n{UiText.T("Open item and recipes ›")}";
            if(text!=_lastTip){_equipmentTip.SetToolTip(this,text);_lastTip=text;}
            Cursor=item is null?Cursors.Default:Cursors.Hand;
        }
        protected override void OnMouseClick(MouseEventArgs e){base.OnMouseClick(e);foreach(var hit in _hits)if(hit.Bounds.Contains(e.Location)){ItemPicked?.Invoke(hit.Id);break;}}
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;_hits.Clear();var c=Detail.Character;
            var left=Math.Clamp((int)(Width*.57),390,650);var right=Width-left-24;
            using var goldPen=new Pen(Color.FromArgb(120,222,191,131));using var background=new SolidBrush(Surface);
            g.FillRectangle(background,0,0,left,Height-12);g.DrawRectangle(goldPen,0,0,left-1,Height-13);
            using var title=new Font("Georgia",18,FontStyle.Bold);using var small=new Font("Segoe UI",9);using var normal=new Font("Segoe UI",11);
            void Text(string text,Font font,Color color,Rectangle rect,TextFormatFlags flags=TextFormatFlags.Left|TextFormatFlags.EndEllipsis)=>TextRenderer.DrawText(g,UiText.T(text),font,rect,color,flags|TextFormatFlags.NoPrefix);
            Text(UiText.F($"Level {c.Level} · {RaceName(c.Race)}"),normal,Gold,new(18,18,left-36,30));
            Text(c.Abilities,small,Muted,new(18,51,left-36,35),TextFormatFlags.WordBreak);
            var portrait=new Rectangle(left/2-76,102,152,275);
            using var shade=new LinearGradientBrush(portrait,Color.FromArgb(43,70,75),Ink,90);g.FillRectangle(shade,portrait);
            if(Portrait is not null)DrawCover(g,Portrait,portrait);
            else
            {
                g.DrawEllipse(goldPen,portrait.X+25,portrait.Y+53,102,102);
                using var emblem=new Font("Georgia",40);Text("✦",emblem,Gold,new(portrait.X+28,portrait.Y+66,100,75),TextFormatFlags.HorizontalCenter);
                Text("CHARACTER PORTRAIT",small,Muted,new(portrait.X+6,portrait.Y+192,140,45),TextFormatFlags.HorizontalCenter|TextFormatFlags.WordBreak);
            }
            Text(Portrait is null?"Add your own in-game screenshot below.":"Personal screenshot · Not a live armor render",small,Muted,new(18,390,left-36,36),TextFormatFlags.HorizontalCenter|TextFormatFlags.WordBreak);
            // Equipment is authoritative data. Artwork is never presented as a render of it.
            // Face/hair/body/tail are internal appearance records, not wearable gear.
            int[] slots=[0,2,7,5,3,4,6,8,15,16,17,18,1,9,10,11,12,27,13,14,26,21];
            for(var i=0;i<slots.Length;i++)
            {
                var slot=slots[i];var item=Detail.Equipment.FirstOrDefault(e=>e.Slot==slot);
                Rectangle rect;
                if(i<14){var col=i<7?0:1;var row=i%7;rect=new Rectangle(col==0?18:left-70,98+row*40,34,34);}
                else{var j=i-14;rect=new Rectangle(18+j%7*((left-36)/7),454+j/7*74,46,46);}
                g.FillRectangle(Brushes.Black,rect);g.DrawRectangle(goldPen,rect);
                if(item is not null)
                {
                    if(icons.TryGetValue(item.IconId,out var icon))g.DrawImage(icon,Rectangle.Inflate(rect,-2,-2));
                    else Text("✦",normal,Gold,rect,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
                    _hits.Add((rect,item.ItemId));
                }
                var name=SlotName(slot);
                if(i<14)
                {
                    var label=i<7?new Rectangle(58,rect.Y+9,Math.Max(30,portrait.Left-64),25):new Rectangle(portrait.Right+6,rect.Y+9,Math.Max(30,left-portrait.Right-82),25);
                    Text(name,small,Muted,label);
                }
                else Text(name,small,Muted,new(rect.X,rect.Bottom+3,(left-36)/7-3,24));
            }
            if(right<180)return;
            var x=left+22;Text("ATTRIBUTES",title,Gold,new(x,15,right,35));
            var y=62;
            foreach(var stat in Detail.Stats)
            {
                Text(stat.Name,normal,Muted,new(x,y,right-90,26));
                Text(stat.Value.ToString("N0"),normal,Color.White,new(x+right-100,y,100,26),TextFormatFlags.Right);y+=31;
            }
            y=Math.Max(y+18,190);g.DrawLine(goldPen,x,y,x+right,y);y+=18;
            foreach(var (label,value) in new[]{("Carried gold",LauncherForm.Money(c.Money)),("Bank gold",LauncherForm.Money(c.BankMoney)),("Honor",Detail.Honor.ToString("N0")),("Vocation",Detail.Vocation.ToString("N0")),("Experience",Detail.Experience.ToString("N0"))})
            {Text(label,small,Muted,new(x,y,right,20));Text(value,normal,Gold,new(x,y+21,right,27));y+=54;}
        }
        private static string SlotName(int slot)=>new[]{"Head","Neck","Chest","Waist","Legs","Hands","Feet","Arms","Back","Ear 1","Ear 2","Ring 1","Ring 2","Undershirt","Underpants","Mainhand","Offhand","Ranged","Instrument","Face","Hair","Glasses","Reserved","Tail","Body","Beard","Backpack","Costume"}[slot];
        protected override void Dispose(bool disposing){if(disposing){Portrait?.Dispose();_equipmentTip.Dispose();}base.Dispose(disposing);}
    }
}
