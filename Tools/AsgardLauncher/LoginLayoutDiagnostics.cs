using System.Reflection;
using System.Text.Json;

namespace AsgardLauncher;

internal static class LoginLayoutDiagnostics
{
    public static void Run(string output)
    {
        var cases=new List<object>();
        foreach(var language in new[]{"en","de"})
        foreach(var scale in new[]{1f,1.25f,1.5f,2f})
        {
            using var form=new LauncherForm(preview:true);
            UiText.SetLanguage(language);
            form.StartPosition=FormStartPosition.Manual;form.Location=new Point(-20000,-20000);
            form.ClientSize=new Size(1060,720);form.Show();Application.DoEvents();
            var panel=form.Controls.OfType<Panel>().Single();
            var table=panel.Controls.OfType<TableLayoutPanel>().Single();
            if(scale!=1)
            {
                form.SuspendLayout();
                foreach(var control in Descendants(form).Reverse())
                    control.Font=new Font(control.Font.FontFamily,control.Font.Size*scale,control.Font.Style);
                panel.Width=(int)(440*scale);
                form.ClientSize=new Size((int)(1060*scale),(int)(720*scale));
                form.ResumeLayout(true);Application.DoEvents();
            }
            foreach(var label in table.Controls.OfType<Label>())
            {
                var preferred=label.GetPreferredSize(new Size(label.Width,0));
                if(label.Height<preferred.Height)
                    throw new InvalidOperationException($"Clipped caption in {language} at {scale}: {label.Text}");
            }
            var rows=table.Controls.Cast<Control>().OrderBy(c=>table.GetRow(c)).ToArray();
            for(var i=1;i<rows.Length;i++)
                if(rows[i].Top<rows[i-1].Bottom)throw new InvalidOperationException("Overlapping login controls");
            if(table.Bottom>panel.ClientSize.Height&&!panel.VerticalScroll.Visible)
                throw new InvalidOperationException("Login actions are unreachable in a short window");
            var user=(TextBox)typeof(LauncherForm).GetField("_user",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(form)!;
            if(user.ReadOnly||!user.Enabled)throw new InvalidOperationException("Account field is not editable");
            user.Text="Different_Player";UiText.SetLanguage(language=="en"?"de":"en");UiText.SetLanguage(language);
            if(user.Text!="Different_Player")throw new InvalidOperationException("Account input overwritten by language switch");
            if(scale==1)
            {
                using var bitmap=new Bitmap(form.Width,form.Height);
                form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));
                bitmap.Save(Path.ChangeExtension(output,$"{language}.png"));
            }
            cases.Add(new{language,fontScale=scale,labelsUnclipped=true,actionsReachable=true,usernameEditable=true});
            form.Close();
        }
        File.WriteAllText(output,JsonSerializer.Serialize(new{passed=true,cases},new JsonSerializerOptions{WriteIndented=true}));
    }
    private static IEnumerable<Control> Descendants(Control parent)
    {
        foreach(Control child in parent.Controls)
        {
            yield return child;
            foreach(var nested in Descendants(child))yield return nested;
        }
    }
}
