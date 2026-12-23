/// The buttons that Telic Desktop finds in a Telic page. The pages own these ids and labels; PageButtonsTests reads the pages and fails if one changes.
public enum PageButtons {
    public static let point = (label: "Point", ids: ["pointBtn", "aflPoint"])   // "Point and comment", or "Pointing (Esc ends)" while it is on
    public static let opener = (label: "Feedback kit: open", ids: ["aflFab"])   // the closed feedback block shows only this
}
