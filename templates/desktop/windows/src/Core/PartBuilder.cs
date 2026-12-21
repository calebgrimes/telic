using System;
using System.Collections.Generic;

namespace Telic
{
    /// <summary>What the app learned about the element under the pointer. The UI Automation code fills it; PartBuilder turns it into a part.</summary>
    public class Facts
    {
        public string Exe = "", App = "", Window = "", Role = "Pane", Name = "", Text, Description, Url;
        public List<Step> Steps = new List<Step>();
        public Rect Px;               // the box in physical pixels on the virtual desktop
        public bool Secure;           // a password field: no name words and no text
    }

    public static class PartBuilder
    {
        static bool Blank(string s) { return s == null || s.Trim().Length == 0; }

        /// <summary>The kind word that part.schema.json knows, for a UIA control type name ("Button").</summary>
        public static string KindOf(string role)
        {
            switch (role)
            {
                case "Button": case "CheckBox": case "RadioButton": case "SplitButton": case "MenuItem": case "TabItem": return "button";
                case "Hyperlink": return "link";
                case "Edit": case "Document": case "ComboBox": case "Spinner": case "Slider": return "field";
                case "Text": return "text";
                case "Image": return "image";
                case "List": case "DataGrid": case "Table": case "Tree": case "Tab": case "Menu": case "ToolBar": return "list";
                case "ListItem": case "DataItem": case "TreeItem": return "tile";
                case "Area": return "region";
                case "Window": return "page";
                case "Group": case "Pane": case "Custom": case "ScrollBar": case "StatusBar": case "TitleBar": return "region";
                default: return "other";
            }
        }

        /// <summary>The plain word for a control type: no code in a name.</summary>
        public static string WordOf(string role)
        {
            switch (role)
            {
                case "Button": return "button";
                case "CheckBox": return "check box";
                case "RadioButton": return "radio button";
                case "SplitButton": return "button";
                case "MenuItem": return "menu item";
                case "TabItem": return "tab";
                case "Hyperlink": return "link";
                case "Edit": return "field";
                case "Document": return "text area";
                case "ComboBox": return "drop-down";
                case "Text": return "text";
                case "Image": return "image";
                case "List": return "list";
                case "ListItem": return "list item";
                case "DataGrid": case "Table": return "table";
                case "DataItem": return "row";
                case "Tree": return "tree";
                case "TreeItem": return "tree item";
                case "Window": return "window";
                case "Slider": return "slider";
                case "Menu": return "menu";
                case "ToolBar": return "toolbar";
                case "Tab": return "tabs";
                default: return "area";
            }
        }

        /// <summary>The part for a note (part.schema.json). Every key it writes is a key of the schema.</summary>
        public static Dictionary<string, object> Make(Facts f, IList<Display> displays, Routes routes)
        {
            return Make(f, displays, routes, new Settings());
        }

        public static Dictionary<string, object> Make(Facts f, IList<Display> displays, Routes routes, Settings st)
        {
            var d = Place.DisplayFor(f.Px, displays);
            if (d == null) throw new InvalidOperationException("No display was found.");
            var box = Place.LocalBox(f.Px, d);
            string word = WordOf(f.Role);
            string window = Limits.Trim(f.Window ?? "", 120);
            string app = string.IsNullOrEmpty(f.App) ? f.Exe : f.App;
            string name = f.Secure ? "Password field"
                : f.Role == "Spot" ? Limits.Trim("Spot in " + app, Limits.NameChars)
                : f.Role == "Area" ? Limits.Trim("Area in " + app, Limits.NameChars)
                : Limits.Trim(Blank(f.Name) ? char.ToUpperInvariant(word[0]) + word.Substring(1) : f.Name.Trim() + " " + word, Limits.NameChars);
            var state = Json.Dict(
                "app", app, "bundle_id", f.Exe, "window", window, "role", f.Role,
                "display", Json.Dict("index", d.Index, "origin", Json.Dict("x", Math.Round(d.OriginX, 2), "y", Math.Round(d.OriginY, 2)), "scale", d.Scale));
            if (!f.Secure && !Blank(f.Description)) state["description"] = Limits.Trim(f.Description, 200);
            if (!string.IsNullOrEmpty(f.Url)) state["url"] = f.Url;
            var part = Json.Dict(
                "id", UiaPath.PartId(f.Exe, f.Steps),
                "name", name,
                "kind", KindOf(f.Role),
                "surface", routes.Surface(f.Exe, app, window, f.Url),
                "location", Limits.Trim(window.Length == 0 ? app : app + ": " + window, 120),
                "box", box.ToObj(),
                "selector", UiaPath.Selector(f.Exe, f.Steps),
                "state", state);
            if (f.Role == "Spot") part["text"] = "Picture only: no app names a part at this spot. If the picture is not clear, ask the person what it shows.";
            else if (f.Role == "Area") part["text"] = !Blank(f.Text) ? Limits.Trim(f.Text, Limits.ExcerptChars) : "A whole area, picture only: no app names a part inside it.";
            else if (!f.Secure && st.TextExcerpt && !Blank(f.Text)) part["text"] = Limits.Trim(f.Text, Limits.ExcerptChars);
            return part;
        }
    }
}
