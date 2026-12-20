import Carbon.HIToolbox
import TelicCore

/// The global Point key, with Carbon RegisterEventHotKey. This route needs no Input Monitoring permission.
final class Hotkey {
    private var ref: EventHotKeyRef?
    private static var handlerRef: EventHandlerRef?
    static var fire: (() -> Void)?

    func unregister() { if let r = ref { UnregisterEventHotKey(r); ref = nil } }

    /// noErr on success. Other codes: the key is taken (-9878) or refused.
    func register(_ key: PointKey, _ action: @escaping () -> Void) -> OSStatus {
        if let r = ref { UnregisterEventHotKey(r); ref = nil }
        guard let code = key.keyCode else { return OSStatus(paramErr) }
        Hotkey.fire = action
        if Hotkey.handlerRef == nil {
            var spec = EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
            InstallEventHandler(GetApplicationEventTarget(), { _, _, _ in Hotkey.fire?(); return noErr }, 1, &spec, nil, &Hotkey.handlerRef)
        }
        let id = EventHotKeyID(signature: OSType(0x54454C43), id: 1)   // 'TELC'
        return RegisterEventHotKey(code, key.carbonModifiers, id, GetApplicationEventTarget(), 0, &ref)
    }
}
