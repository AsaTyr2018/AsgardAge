using System.Drawing.Drawing2D;

namespace AsgardLauncher;

internal sealed class SmoothPanel:Panel
{public SmoothPanel(){DoubleBuffered=true;ResizeRedraw=true;}}
internal sealed class SmoothTable:TableLayoutPanel
{public SmoothTable(){DoubleBuffered=true;}}
internal sealed class SmoothFlow:FlowLayoutPanel
{public SmoothFlow(){DoubleBuffered=true;}}
internal sealed class CompanionStripColors:ProfessionalColorTable
{
    private static Color Panel=>Color.FromArgb(21,45,52);
    private static Color Selected=>Color.FromArgb(44,75,79);
    public override Color ToolStripDropDownBackground=>Panel;
    public override Color ImageMarginGradientBegin=>Panel;
    public override Color ImageMarginGradientMiddle=>Panel;
    public override Color ImageMarginGradientEnd=>Panel;
    public override Color MenuItemSelected=>Selected;
    public override Color MenuItemSelectedGradientBegin=>Selected;
    public override Color MenuItemSelectedGradientEnd=>Selected;
    public override Color ButtonSelectedGradientBegin=>Selected;
    public override Color ButtonSelectedGradientMiddle=>Selected;
    public override Color ButtonSelectedGradientEnd=>Selected;
    public override Color ButtonCheckedGradientBegin=>Selected;
    public override Color ButtonCheckedGradientMiddle=>Selected;
    public override Color ButtonCheckedGradientEnd=>Selected;
    public override Color ToolStripBorder=>Panel;
}
internal sealed class SmoothGrid:DataGridView
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]private static extern IntPtr SendMessage(IntPtr handle,int message,IntPtr wParam,IntPtr lParam);
    public SmoothGrid(){DoubleBuffered=true;}
    public void BeginUpdate(){if(IsHandleCreated)SendMessage(Handle,0x000B,IntPtr.Zero,IntPtr.Zero);}
    public void EndUpdate(){if(IsHandleCreated){SendMessage(Handle,0x000B,new IntPtr(1),IntPtr.Zero);Invalidate();}}
}

/// <summary>Aspect-preserving background crop with a readable foreground gradient.</summary>
internal sealed class CoastBanner(Image image):Control
{
    public CoastBanner(Image image,string title):this(image){Text=title;DoubleBuffered=true;ResizeRedraw=true;}
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);if(Width<=0||Height<=0)return;
        var scale=Math.Max((float)Width/image.Width,(float)Height/image.Height);
        var sourceWidth=Width/scale;var sourceHeight=Height/scale;
        var crop=new RectangleF((image.Width-sourceWidth)/2,Math.Max(0,(image.Height-sourceHeight)*.42f),sourceWidth,sourceHeight);
        e.Graphics.InterpolationMode=InterpolationMode.HighQualityBicubic;
        e.Graphics.DrawImage(image,ClientRectangle,crop,GraphicsUnit.Pixel);
        using var shade=new LinearGradientBrush(ClientRectangle,Color.FromArgb(220,12,27,34),Color.FromArgb(25,12,27,34),0f);
        e.Graphics.FillRectangle(shade,ClientRectangle);
        using var titleFont=new Font("Georgia",25,FontStyle.Bold);
        TextRenderer.DrawText(e.Graphics,Text,titleFont,new Rectangle(28,Height/2-35,Width-56,60),Color.FromArgb(233,207,157),TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(e.Graphics,UiText.T("YOUR WORLD, WITHIN REACH"),Font,new Point(30,Height/2+29),Color.FromArgb(221,230,220));
    }
}
