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
    /// It reads no store and sends nothing. It needs a Windows desktop session (the windows are really created). The Mac build has the same switch.
    /// </summary>
    partial class Controller
    {
        public int PanelsPng(string dir)
        {
            settings = Settings.FromJson(null);     // no Start(): the Settings window reads the defaults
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
            try
            {
                foreach (bool dark in new[] { false, true })
                {
                    Theme.Force = dark; string mode = dark ? "dark" : "light";
                    var one = new CommentForm(1.0); one.SetPicks(new List<string> { "Save" }); one.SetHead("1 part: Save"); one.Location = new Point(40, 40); Snap(one, dir, "comment", mode); n++;
                    var many = new CommentForm(1.0); many.SetPicks(new List<string> { "Save", "File menu", "Status bar" }); many.SetHead("3 parts"); many.ShowError("Write a few words first."); many.Location = new Point(40, 40); Snap(many, dir, "comment-chips", mode); n++;
                    foreach (var c in new[] { new[] { "waiting", "WAIT  2 notes  ·  14 s", "1" }, new[] { "working", "WORKING  1", "1" }, new[] { "done", "DONE  1", "0" }, new[] { "cancel", "NOT SENT  2 notes kept", "1" } })
                    {
                        var chip = new ChipForm(); chip.Set(c[0], c[1], c[2] == "1", "Example chip"); Snap(chip, dir, "chip-" + c[0], mode); n++;
                    }
                    var list = new ListForm(1.0);
                    list.SetRows(new List<ListForm.Row> {
                        new ListForm.Row { Surface = "desktop", NoteId = "a", Words = "Why does Save do nothing when the file is empty?", Label = "WAIT  [desktop]  Why does Save do nothing when the file is empty?" },
                        new ListForm.Row { Surface = "desktop", NoteId = "b", Words = "Make this label larger.", Label = "WAIT  [desktop]  Make this label larger." } });
                    Snap(list, dir, "notes-list", mode); n++;
                    var items = new List<CardItem> {
                        new CardItem { Key = "q", Kind = "question", Word = "", Part = "Save", App = "Notepad", You = "Why does this button do nothing?", Text = "Do you want an empty file to save as zero bytes, or to ask first?", Choices = new List<string> { "Zero bytes", "Ask first" } },
                        new CardItem { Key = "d", Kind = "done", Word = "DONE", Part = "Status bar", App = "Notepad", You = "Make this label larger.", Text = "The label is now 14 points. It is in the Status bar.", Shot = pic },
                        new CardItem { Key = "w", Kind = "agent", Word = "WORKING", Part = "File menu", App = "Notepad", You = "Add a Recent files item.", Text = "I am reading how the menu is built." },
                        new CardItem { Key = "n", Kind = "notice", Word = "", Part = "", App = "", Text = "The worker did not answer. Your note is kept." } };
                    foreach (var it in items)
                    {
                        var card = new CardForm(it, 1.0, 1.0, it.Key == "d" ? mic : null); card.Location = new Point(40, 40); Snap(card, dir, "card-" + it.Kind, mode); n++;
                    }
                    var review = new ReviewForm(1.0, 1.0); review.SetItems(items, mic); review.Location = new Point(40, 40); Snap(review, dir, "review", mode); n++;
                    Snap(new SettingsForm(this), dir, "settings", mode); n++;
                }
            }
            catch (Exception ex) { Console.Error.WriteLine("✖ " + ex.Message + "\n" + ex.StackTrace); return 1; }
            finally { Theme.Force = null; }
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
