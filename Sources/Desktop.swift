import AppKit

func visibleDeskOrigin(_ frame:CGRect,onScreenAt release:CGPoint?=nil)->CGPoint {
    let center=CGPoint(x:frame.midX,y:frame.midY)
    let screens=NSScreen.screens
    let screen=release.flatMap { point in screens.first { $0.frame.contains(point) } }
        ?? screens.first { $0.frame.contains(center) } ?? NSScreen.main
    guard let area=screen?.visibleFrame else { return frame.origin }
    return CGPoint(x:max(area.minX,min(frame.minX,area.maxX-frame.width)),
                   y:max(area.minY,min(frame.minY,area.maxY-frame.height)))
}

final class DeskPanel: NSPanel {
    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }
}

final class Desk: NSObject, NSApplicationDelegate, NSMenuItemValidation, NSMenuDelegate {
    var panel: NSPanel!
    var pet: PetView!
    var reader: Process?
    var received = Data()
    var quitting = false
    var restarted = false
    let berries=BerryDesk(props:art.props)
    let sizes = [(70,"Pocket · 70%"), (100,"Classic · 100%"), (150,"Chonky · 150%")]
    var percent = 100
    var crossing: Crossing?
    var tripStart = 0.0
    var home = CGPoint.zero
    var edgeSign: CGFloat = 1
    var snoozing = false
    var previewReturn = false
    var readerOffline = false
    /// Opens a web page in your browser (checks capture it instead).
    var openLink: (URL) -> Void = { NSWorkspace.shared.open($0) }
    func applicationDidFinishLaunching(_ notification: Notification) {
        placeCompanion()
        placeStatusItem(icon: art.menuBarIcon)
        startReader()
    }
    func placeCompanion() {
        pet = PetView(art: art,routinesDefaults:defaults)
        panel = DeskPanel(contentRect: pet.bounds, styleMask: [.borderless, .nonactivatingPanel],
                          backing: .buffered, defer: false)
        panel.backgroundColor = .clear
        panel.isOpaque = false
        panel.hasShadow = false
        panel.level = .floating
        panel.hidesOnDeactivate = false
        panel.isReleasedWhenClosed = false
        panel.isMovableByWindowBackground = false
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .ignoresCycle]
        panel.ignoresMouseEvents = true
        panel.contentView = pet
        pet.berryDesk=berries
        pet.onTick={ [weak self] now in self?.travel(now) }
        pet.onDismiss={ [weak self] sign in self?.dismiss(sign) }
        pet.onNewAlert={ [weak self] in
            if self?.snoozing == true { self?.previewReturn=false; self?.comeBack() }
        }
        let stored=defaults.integer(forKey:"sizePercent")
        if sizes.contains(where: { $0.0==stored }) { percent=stored }
        applySize()
        pet.onMoved = { [weak self] in self?.savePosition() }
        pet.onMenu = { [weak self] event in self?.menu(event) }
        let screen = NSScreen.main?.visibleFrame ?? NSRect(x: 0, y: 0, width: 1000, height: 800)
        let proposed = defaults.string(forKey: "position").map(NSPointFromString)
        panel.setFrameOrigin(proposed ?? NSPoint(x: screen.maxX - panel.frame.width, y: screen.minY + 5))
        ensureVisible()
        panel.orderFrontRegardless()
    }
    func applicationDidChangeScreenParameters(_ notification: Notification) {
        pet.cancelCarry()
        if snoozing || crossing != nil {
            pet.endTreat()
            panel.setFrameOrigin(home);ensureVisible();home=panel.frame.origin
            // A trip cut short by the display change: a "Call Cronk back" made on his way out still
            // brings him back; a comeback cut short leaves no call behind.
            if snoozing {
                crossing=nil;panel.orderOut(nil);pet.setClock(active:false)
                if previewReturn { previewReturn=false;comeBack() }
            } else { crossing=nil;pet.rest();previewReturn=false }
        } else { ensureVisible();pet.retargetTreat() }   // a berry in flight re-aims where he now stands
        if !snoozing { pet.setClock(active:true) }
    }
    func applySize() {
        let s=CGFloat(percent)/100, old=panel.frame
        let size=NSSize(width:(designSize.width*s).rounded(),height:(designSize.height*s).rounded())
        let rect=NSRect(x:old.midX-size.width/2,y:old.minY,width:size.width,height:size.height)
        panel.setFrame(rect,display:false)
        pet.setFrameSize(size)
        pet.setBoundsSize(designSize)
        pet.needsDisplay=true
    }
    func screenForHome() -> NSScreen? {
        let p=CGPoint(x:home.x+panel.frame.width/2,y:home.y+panel.frame.height/2)
        return NSScreen.screens.first { $0.frame.contains(p) } ?? panel.screen ?? NSScreen.main
    }
    func trip(entering: Bool) -> Crossing? {
        guard let screen=screenForHome() else { return nil }
        let edge = edgeSign<0 ? screen.frame.minX-panel.frame.width : screen.frame.maxX
        return Crossing(from:panel.frame.origin,home:home,edge:edge,scale:CGFloat(percent)/100,entering:entering,sign:edgeSign)
    }
    func dismiss(_ direction: CGFloat) {
        guard crossing==nil, !snoozing else { return }
        pet.cancelCarry()   // a drop still falling lands first, so home is where he lands
        home=panel.frame.origin
        edgeSign=direction
        guard let path=trip(entering:false) else { return }
        pet.quietForTrip()
        pet.travelling=true; panel.ignoresMouseEvents=true
        snoozing=true;crossing=path;tripStart=ProcessInfo.processInfo.systemUptime
    }
    func comeBack() {
        guard snoozing, let path=trip(entering:true) else { return }
        snoozing=false;pet.away=false;pet.travelling=true
        crossing=path;tripStart=ProcessInfo.processInfo.systemUptime
        let first=path.sample(0)
        panel.setFrameOrigin(first.0); pet.act(first.1,frame:first.2,facingLeft:edgeSign>0)
        pet.setClock(active:true);panel.orderFrontRegardless()
    }
    func travel(_ now: Double) {
        guard let path=crossing else { return }
        let elapsed=now-tripStart
        if elapsed>=path.length {
            crossing=nil
            if path.entering {
                // Back at his spot, clamped on screen: a size picked while he was home can make it overhang.
                panel.setFrameOrigin(home);ensureVisible();home=panel.frame.origin
                pet.rest();previewReturn=false
            } else {
                pet.away=true;panel.orderOut(nil);pet.setClock(active:false)
                if previewReturn { comeBack() }
            }
            return
        }
        let (p,name,frame)=path.sample(elapsed)
        panel.setFrameOrigin(p)
        pet.act(name,frame:frame,facingLeft:path.entering ? edgeSign>0 : edgeSign<0)
    }
    /// Opening the app again while he is home calls him back, as "Call Cronk back" does.
    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        callBack()
        return true
    }
    func ensureVisible() {
        guard let panel = panel else { return }
        let f = panel.frame
        let origin=visibleDeskOrigin(f)
        if origin != f.origin { panel.setFrameOrigin(origin) }
    }
    func savePosition() {
        if !snoozing && crossing==nil { ensureVisible();home=panel.frame.origin }
        defaults.set(NSStringFromPoint(home),forKey:"position")
    }

    func startReader() {
        let proc = Process()
        proc.executableURL = URL(fileURLWithPath: "/usr/bin/python3")
        proc.arguments = ["-B", "-u", resources.appendingPathComponent("bridge/companion.py").path]
        let pipe = Pipe()
        proc.standardOutput = pipe
        pipe.fileHandleForReading.readabilityHandler = { [weak self] handle in
            let chunk = handle.availableData
            if chunk.isEmpty { handle.readabilityHandler = nil; return }
            DispatchQueue.main.async { self?.consume(chunk) }
        }
        proc.terminationHandler = { [weak self] _ in
            DispatchQueue.main.async {
                guard let self = self, !self.quitting else { return }
                self.reader = nil
                if !self.restarted {
                    self.restarted = true
                    self.received.removeAll()
                    self.startReader()
                } else {
                    self.readerOffline = true
                }
            }
        }
        do { try proc.run(); reader = proc }
        catch { readerOffline = true }
    }
    func consume(_ chunk: Data) {
        received.append(chunk)
        while let end = received.firstIndex(of: 10) {
            let line = received[..<end]
            if let value = try? JSONDecoder().decode(Update.self, from: line) { pet.update(value) }
            received.removeSubrange(...end)
        }
    }
    func applicationWillTerminate(_ notification: Notification) {
        quitting = true
        pet?.cancelCarry();pet?.endTreat()
        if reader?.isRunning == true { reader?.terminate() }
        savePosition()
    }
    func item(_ title: String, _ action: Selector) -> NSMenuItem {
        let entry = NSMenuItem(title: title, action: action, keyEquivalent: "")
        entry.target = self
        return entry
    }
    func menu(_ event: NSEvent) {
        NSMenu.popUpContextMenu(contextMenu(previews: event.modifierFlags.contains(.option)), with: event, for: pet)
    }
    /// His right-click menu: only the essentials, then "Let Cronk go home". Quit lives in the menu
    /// bar icon's menu; with ⌥ Option held it sits here too, in case macOS hides that icon.
    func contextMenu(previews: Bool) -> NSMenu {
        let menu = NSMenu()
        for entry in usualItems(previews: previews) { menu.addItem(entry) }
        menu.addItem(.separator())
        menu.addItem(item("Let Cronk go home", #selector(goHome)))
        if previews { menu.addItem(item("Quit Cronk", #selector(quitApp))) }
        return menu
    }
    /// The lines his right-click menu and the menu bar icon's menu share; ⌥ Option adds the previews
    /// used to review his acting.
    func usualItems(previews: Bool) -> [NSMenuItem] {
        var items = [NSMenuItem]()
        if readerOffline {
            let down = NSMenuItem(title: "Session reader is offline", action: nil, keyEquivalent: "")
            down.isEnabled = false
            items += [down, .separator()]
        }
        items.append(item("Give Cronk a berry", #selector(feed)))
        let hush = item("Quiet for an hour", #selector(toggleQuiet))
        hush.state = pet.isQuiet ? .on : .off
        items.append(hush)
        if previews {
            items += [.separator(), item("Preview the alert comeback", #selector(rehearse)),
                      item("Preview the sign", #selector(previewSign)), item("Preview calm life", #selector(previewCalm)),
                      item("Preview reading", #selector(previewReading))]
        }
        items.append(.separator())
        let sizeMenu = NSMenu()
        for (value,label) in sizes {
            let option=item(label,#selector(resize(_:)))
            option.tag=value; option.state=value==percent ? .on : .off; sizeMenu.addItem(option)
        }
        let size = NSMenuItem(title: "Size", action: nil, keyEquivalent: "")
        size.submenu = sizeMenu
        items += [size, item("Connect project approval alerts…", #selector(connect)),
                  item("Connect Hermes alerts…", #selector(connectHermes)),
                  item("Learn to animate any creature", #selector(workshop))]
        return items
    }
    /// The Cronk icon in the menu bar, there while the app runs.
    var statusItem: NSStatusItem?
    /// Puts his icon in the menu bar (his name when the image is missing), replacing any earlier one.
    /// Its menu is rebuilt each time it opens, so ⌥ Option and where he is are always current.
    func placeStatusItem(icon: NSImage?) {
        if let old=statusItem { NSStatusBar.system.removeStatusItem(old) }
        let entry=NSStatusBar.system.statusItem(withLength:icon == nil ? NSStatusItem.variableLength : NSStatusItem.squareLength)
        if let icon { entry.button?.image=icon } else { entry.button?.title="Cronk" }
        entry.button?.toolTip="Cronk";entry.button?.setAccessibilityLabel("Cronk")   // VoiceOver names it
        let menu=NSMenu();menu.delegate=self;entry.menu=menu
        statusItem=entry
    }
    func menuNeedsUpdate(_ menu: NSMenu) {
        guard menu === statusItem?.menu else { return }
        menu.items=statusItems(previews:NSEvent.modifierFlags.contains(.option))
    }
    /// The menu bar icon's menu: "Call Cronk back" while he is away, else "Let Cronk go home"; his
    /// usual lines; "Quit Cronk".
    func statusMenu(previews: Bool) -> NSMenu {
        let menu=NSMenu();menu.items=statusItems(previews:previews);return menu
    }
    private func statusItems(previews: Bool) -> [NSMenuItem] {
        let first=snoozing ? item("Call Cronk back",#selector(callBack)) : item("Let Cronk go home",#selector(goHome))
        return [first, .separator()] + usualItems(previews:previews) + [.separator(), item("Quit Cronk",#selector(quitApp))]
    }
    @objc func feed() { pet.giveBerry(from:NSEvent.mouseLocation) }
    /// No berry while a request waits for you, while he is catching one, or while he shows his sign;
    /// no going home while he is still on his way back.
    func validateMenuItem(_ menuItem: NSMenuItem) -> Bool {
        switch menuItem.action {
        case #selector(feed): return pet.canGiveBerry
        case #selector(goHome): return crossing == nil
        case #selector(rehearse): return crossing == nil && !snoozing
        default: return true
        }
    }
    /// "Let Cronk go home": he waves and leaves by the nearest screen edge, as a swipe sends him. He
    /// comes back for the next request, when you call him, or when you open the app again.
    @objc func goHome() {
        let screen=panel.screen?.frame ?? .zero
        dismiss(panel.frame.midX>screen.midX ? 1 : -1)
    }
    /// "Call Cronk back": home, he sprints back to his spot; still walking off, he comes back the
    /// moment he is out of sight.
    @objc func callBack() {
        guard snoozing else { return }
        if crossing == nil { comeBack() } else { previewReturn=true }
    }
    @objc func previewSign() { pet.previewSign() }
    @objc func previewCalm() { pet.previewCalm() }
    @objc func previewReading() { pet.previewActivity("Read") }
    @objc func toggleQuiet() { pet.toggleQuiet() }
    /// "Preview the alert comeback": out on his spot, he leaves and comes straight back. Away or on
    /// a trip, it does nothing (and its line is greyed).
    @objc func rehearse() {
        guard crossing==nil, !snoozing else { return }
        previewReturn=true;goHome()
        if crossing==nil { previewReturn=false }   // no trip started (no screen to leave by)
    }
    @objc func resize(_ sender: NSMenuItem) {
        guard sizes.contains(where:{ $0.0==sender.tag }) else { return }
        percent=sender.tag;applySize();savePosition();defaults.set(percent,forKey:"sizePercent")
        pet.retargetTreat()   // a berry in flight re-aims at his mouth at the new size
    }
    @objc func quitApp() { NSApp.terminate(nil) }
    /// Walter's Creature Animation Workshop on Patreon: one quiet menu line, straight to the page.
    @objc func workshop() { if let url = workshopURL() { openLink(url) } }
    @objc func connect() {
        let picker = NSOpenPanel()
        picker.canChooseDirectories = true; picker.canChooseFiles = false
        picker.allowsMultipleSelection = false; picker.prompt = "Connect alerts"
        picker.message = "Choose a coding project. Cronk adds local approval hooks to its .codex/hooks.json and .claude/settings.local.json."
        guard picker.runModal() == .OK, let folder = picker.url else { return }
        let proc = Process()
        proc.executableURL = URL(fileURLWithPath: "/usr/bin/python3")
        proc.arguments = ["-B", resources.appendingPathComponent("tools/connect.py").path, folder.path]
        do {
            try proc.run(); proc.waitUntilExit()
            if proc.terminationStatus == 0 {
                let info = NSAlert()
                info.messageText = "Approval hooks connected"
                info.informativeText = "Open this project in Codex and review Cronk’s command in /hooks. Start a fresh Claude Code session in the project to load its hooks."
                info.runModal()
            } else { problem("Couldn’t update the hooks", "The connector couldn’t change this project’s hook files.") }
        } catch { problem("Couldn’t open the connector", "macOS couldn’t start /usr/bin/python3.") }
    }
    /// "Connect Hermes alerts…": Cronk's relay as a shell hook in every Hermes Agent profile
    /// (tools/connect.py --hermes), approved in each profile's allowlist since Hermes never asks.
    @objc func connectHermes() {
        let proc = Process()
        proc.executableURL = URL(fileURLWithPath: "/usr/bin/python3")
        proc.arguments = ["-B", resources.appendingPathComponent("tools/connect.py").path, "--hermes"]
        let errors = Pipe()
        proc.standardError = errors
        do {
            try proc.run(); proc.waitUntilExit()
            let skipped = String(decoding: errors.fileHandleForReading.readDataToEndOfFile(), as: UTF8.self)
                .trimmingCharacters(in: .whitespacesAndNewlines)
            if proc.terminationStatus == 0 {
                let info = NSAlert()
                info.messageText = "Hermes alerts connected"
                info.informativeText = "Cronk now follows your Hermes sessions. Hermes picks the hooks up within about 30 seconds; check with: hermes hooks list."
                    + (skipped.isEmpty ? "" : "\n\nLeft as they are, because Cronk couldn’t read their hooks safely:\n" + skipped)
                if !skipped.isEmpty { info.alertStyle = .warning }
                info.runModal()
            } else { problem("Hermes isn’t set up here", "Cronk couldn’t find Hermes Agent’s settings (config.yaml) in ~/.hermes.") }
        } catch { problem("Couldn’t open the connector", "macOS couldn’t start /usr/bin/python3.") }
    }
    func problem(_ title: String, _ detail: String) {
        let info = NSAlert()
        info.alertStyle = .warning
        info.messageText = title
        info.informativeText = detail
        info.runModal()
    }
}

