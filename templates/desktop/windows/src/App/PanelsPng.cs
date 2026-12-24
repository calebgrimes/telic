using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace Telic
{
    /// <summary>
    /// --panels-png &lt;dir&gt;: draw every panel in the light look and in the dark look, with fixed example words, and write one PNG for each.
    /// The Requests pictures come from the real panel on a made-up store in a temporary folder. It reads no real file and sends nothing. It needs a Windows desktop session (the windows are really created). The Mac build has the same switch.
    /// </summary>
    partial class Controller
    {
        public int PanelsPng(string dir)
        {
            Directory.CreateDirectory(dir);
            string pic = Path.Combine(Path.GetTempPath(), "telic-panels-fixture.png");
            using (var bmp = new Bitmap(220, 140))
            {
                using (var g = Graphics.FromImage(bmp))
                using (var br = new LinearGradientBrush(new Rectangle(0, 0, 220, 140), Color.FromArgb(0, 114, 178), Color.FromArgb(230, 159, 0), 35f)) g.FillRectangle(br, 0, 0, 220, 140);
                bmp.Save(pic, ImageFormat.Png);
            }
            int n = 0;
            var mic = PointKey.Parse("Ctrl+Alt+D");
            var list = new Bitmap(388, 144, PixelFormat.Format24bppRgb);      // an open list, light and dark: the items by the code that draws them; Windows draws the line around the list
            try
            {
                foreach (bool dark in new[] { false, true })
                {
                    Theme.Force = dark; string mode = dark ? "dark" : "light";
                    var one = new CommentForm(1.0); one.SetPicks(new List<string> { "Save" }); one.SetHead("1 part: Save"); one.Location = new Point(40, 40); Snap(one, dir, "comment", mode); n++;
                    var many = new CommentForm(1.0); many.SetPicks(new List<string> { "Save", "File menu", "Status bar" }); many.SetHead("3 parts"); many.ShowError("Write a few words first."); many.Location = new Point(40, 40); Snap(many, dir, "comment-chips", mode); n++;
                    foreach (var c in new[] { new[] { "waiting", "WAIT  2 notes  ·  14 s", "1" }, new[] { "working", "WORKING  1", "0" }, new[] { "done", "DONE  1", "0" }, new[] { "cancel", "NOT SENT  2 notes kept", "1" } })
                    {
                        var chip = new ChipForm(); chip.Set(c[0], c[1], c[2] == "1", "Example chip"); Snap(chip, dir, "chip-" + c[0], mode); n++;
                    }
                    var items = new List<CardItem> {
                        new CardItem { Key = "q", Kind = "question", Word = "", Part = "Save", App = "Notepad", You = "Why does this button do nothing?", Text = "Do you want an empty file to save as zero bytes, or to ask first?", Choices = new List<string> { "Zero bytes", "Ask first" } },
                        new CardItem { Key = "d", Kind = "done", Word = "DONE", Part = "Status bar", App = "Notepad", You = "Make this label larger.", Text = "The label is now 14 points. It is in the Status bar.", Shot = pic },
                        new CardItem { Key = "w", Kind = "agent", Word = "WORKING", Part = "File menu", App = "Notepad", You = "Add a Recent files item.", Text = "I am reading how the menu is built." },
                        new CardItem { Key = "e", Kind = "question", Part = "Save & close", App = "Notepad", Text = "What must Save & close do with an empty file?" },
                        new CardItem { Key = "l", Kind = "question", Part = "The button with the longest name in the whole window", App = "Notepad", Text = string.Join(" ", System.Linq.Enumerable.Repeat("This question has more words than the card has room for, so its text scrolls.", 9)), Choices = new List<string> { "One", "The second choice", "A third choice that is so long that it does not fit on one line of the card" } },
                        new CardItem { Key = "g", Kind = "question", Ai = "gemini", Part = "Total", App = "Notepad", Text = "Gemini changed total.css. Put it in my-website?", Choices = new List<string> { "Put it in", "No, leave it out" } },
                        new CardItem { Key = "n", Kind = "notice", Word = "", Part = "", App = "", Text = "The worker did not answer. Your note is kept." } };
                    foreach (var it in items)
                    {
                        var card = new CardForm(it, it.Kind == "notice" ? null : new Draft { Text = it.Key == "e" ? "Ask first & keep the name" : "", Error = it.Key == "e" ? "Not saved: The question file is gone or damaged." : null }, 1.0, 1.0, it.Key == "d" ? mic : null, x => null); card.Location = new Point(40, 40); Snap(card, dir, "card-" + (it.Key == "e" ? "error" : it.Key == "l" ? "long" : it.Key == "g" ? "gemini" : it.Kind), mode); n++;
                    }
                    n += RequestsPng(dir, mode, pic);
                    Action<string, bool, AgentsModel> agents = (name, open, m) => { Agents = m; m.Open = open; Snap(new SettingsForm(this), dir, name, mode); n++; };
                    const string site = "C:\\Projects\\my-website";
                    agents("settings", false, AgentsModel.Sample(null, true, "claude", null));
                    agents("agents", true, AgentsModel.Sample(null, true, "claude", null)); agents("agents-used", true, AgentsModel.Sample(null, true, "gemini", site));
                    agents("agent-claude-back", true, AgentsModel.Sample("claude", false, "gemini", site)); agents("settings-gemini", false, AgentsModel.Sample(null, true, "gemini", site));
                    agents("agent-gemini-used", true, AgentsModel.Sample("gemini", true, "gemini", site));
                    foreach (var id in new[] { "claude", "codex", "gemini", "my-bot" }) agents("agent-" + id, true, AgentsModel.Sample(id, true, "claude", null));
                    var script = AgentsModel.Sample("my-bot", true, "claude", null); script.List[3].Start[0] = "C:\\x.cmd"; script.States["my-bot"].Why = AgentLinks.NotSafe; agents("agent-cmd-file", true, script);
                    using (var open = new TelicCombo(1)) using (var on = new Panel { Size = new Size(184, 144) })
                    {
                        open.Items.AddRange(new object[] { "Normal (20 s)", "5 s", "15 s", "30 s", "60 s", "Only when I press Send" }); open.SelectedIndex = 0;
                        on.Paint += (a, e) => { for (int i = 0; i < 6; i++) open.DrawOne(e.Graphics, new Rectangle(0, i * 24, 184, 24), i, i == 2); };
                        on.DrawToBitmap(list, new Rectangle(dark ? 204 : 0, 0, 184, 144));
                    }
                }
                list.Save(Path.Combine(dir, "settings-list.png"), ImageFormat.Png); n++;
            }
            catch (Exception ex) { Console.Error.WriteLine("✖ " + ex.Message + "\n" + ex.StackTrace); return 1; }
            finally { Theme.Force = null; list.Dispose(); }
            Console.WriteLine("✔ wrote " + n + " pictures to " + dir);
            return 0;
        }

        static void Snap(Form f, string dir, string name, string mode)
        {
            f.Show();
            Pump(250);
            using (var bmp = new Bitmap(f.Width, f.Height))
            {
                f.DrawToBitmap(bmp, new Rectangle(Point.Empty, f.Size));
                bmp.Save(Path.Combine(dir, name + "-" + mode + ".png"), ImageFormat.Png);
            }
            f.Close(); f.Dispose();
        }
    }
}
