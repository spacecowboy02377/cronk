import AppKit

let resources = Bundle.main.resourceURL!
let art = try Art(folder: resources.appendingPathComponent("art"))
let defaults = UserDefaults.standard

let app = NSApplication.shared
// LaunchServices normally reuses the running accessory. Avoid two readers if invoked directly.
if NSRunningApplication.runningApplications(withBundleIdentifier: "studio.tamagocode.croco")
    .contains(where: { $0.processIdentifier != ProcessInfo.processInfo.processIdentifier }) { exit(0) }
app.setActivationPolicy(.accessory)
let desk = Desk()
app.delegate = desk
app.run()
