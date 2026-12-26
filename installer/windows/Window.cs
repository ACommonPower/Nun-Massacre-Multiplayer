using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("Nun Massacre Multiplayer - Install")]
[assembly: AssemblyProduct("Nun Massacre Multiplayer")]
[assembly: AssemblyVersion("0.9.0.0")]

namespace NunMPInstall
{
    static class Program
    {
        [STAThread] static void Main() { Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); Application.Run(new Window()); }
    }

    class Window : Form
    {
        string game; readonly Label where, say; readonly Button go, other, remove;
        static readonly Color Dim = Color.FromArgb(150, 150, 150), Red = Color.FromArgb(158, 8, 10);

        public Window()
        {
            Text = "Nun Massacre Multiplayer"; BackColor = Color.Black; ForeColor = Color.White; Font = new Font("Consolas", 11f); SuspendLayout(); AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(640, 272 + 250); FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            Controls.Add(new PictureBox { Image = Image.FromStream(Assembly.GetExecutingAssembly().GetManifestResourceStream("banner.png")), SizeMode = PictureBoxSizeMode.StretchImage, Location = new Point(0, 0), Size = new Size(640, 272) });
            where = new Label { Location = new Point(28, 286), Size = new Size(584, 48), ForeColor = Dim }; Controls.Add(where);
            go = B("INSTALL", 28, 342, 184); other = B("OTHER FOLDER", 228, 342, 184); remove = B("REMOVE", 428, 342, 184);
            say = new Label { Location = new Point(28, 402), Size = new Size(584, 108) }; Controls.Add(say);
            go.Click += (s, e) => { if (done) Play(); else Install(); }; other.Click += (s, e) => Pick(); remove.Click += (s, e) => Remove();
            ResumeLayout(false); PerformAutoScale(); go.Enabled = remove.Enabled = false; where.Text = "Looking for the game...";
            Shown += async (s, e) => { var g = await System.Threading.Tasks.Task.Run(() => Core.Find(Core.Places())); if (game == null) Set(g); };
        }
        bool done;
        Button B(string t, int x, int y, int w)
        {
            var b = new Button { Text = t, Location = new Point(x, y), Size = new Size(w, 40), FlatStyle = FlatStyle.Flat, BackColor = Color.Black, ForeColor = Color.White };
            b.FlatAppearance.BorderColor = Color.White; b.FlatAppearance.MouseOverBackColor = Red; Controls.Add(b); return b;
        }

        void Set(string g)
        {
            game = g; done = false; go.Text = "INSTALL"; go.Enabled = g != null; remove.Enabled = g != null && Core.IsInstalled(g);
            where.Text = g == null ? "Game not found. Choose OTHER FOLDER." : "Game: " + g;
            if (g == null) { say.Text = ""; return; }
            bool known = true; try { known = Core.IsKnown(g); } catch { }
            say.Text = !known ? "Other game version: it may not work." : Core.IsInstalled(g) ? "Installed." : "";
        }
        void Pick()
        {
            using (var d = new OpenFileDialog { Title = "Where is Nun Massacre.exe?", Filter = "Nun Massacre|" + Core.Exe, CheckFileExists = true })
                if (d.ShowDialog(this) == DialogResult.OK) { var g = Path.GetDirectoryName(d.FileName); if (Core.IsGame(g)) Set(g); else MessageBox.Show(this, "Game files are missing in that folder.", Text); }
        }
        bool Running() { if (Process.GetProcessesByName("Nun Massacre").Length == 0) return false; say.Text = "Close Nun Massacre first."; return true; }

        void Install()
        {
            if (Running()) return;
            try
            {
                using (var z = Assembly.GetExecutingAssembly().GetManifestResourceStream("mod.zip")) Core.Install(game, z);
                done = true; remove.Enabled = true; go.Text = "PLAY";
                say.Text = "Installed.";
            }
            catch (UnauthorizedAccessException) { Admin(); }
            catch (Exception x) { say.Text = "That did not work: " + x.Message; }
        }
        void Admin()
        {
            if (MessageBox.Show(this, "This folder needs administrator rights. Continue?", Text, MessageBoxButtons.YesNo) != DialogResult.Yes) { say.Text = "Nothing was installed."; return; }
            try { Process.Start(new ProcessStartInfo(Application.ExecutablePath) { Verb = "runas", UseShellExecute = true }); Close(); } catch { say.Text = "Nothing was installed."; }
        }
        void Remove()
        {
            if (Running() || MessageBox.Show(this, "Remove the multiplayer mod?", Text, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            try { Core.Remove(game); Set(game); say.Text = "Removed."; } catch (UnauthorizedAccessException) { Admin(); } catch (Exception x) { say.Text = x.Message; }
        }
        void Play()
        {
            try { Process.Start(new ProcessStartInfo(Path.Combine(game, Core.Exe)) { WorkingDirectory = game, UseShellExecute = true }); Close(); } catch (Exception x) { say.Text = x.Message; }
        }
    }
}
