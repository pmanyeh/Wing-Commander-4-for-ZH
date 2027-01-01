import AppKit
import Darwin

let appName = "《銀河飛將 IV》正體中文版 \(version)"

func ask(_ title: String, _ info: String, _ buttons: [String]) -> Int {
    let alert = NSAlert()
    alert.messageText = title
    alert.informativeText = info
    for name in buttons { alert.addButton(withTitle: name) }
    return alert.runModal().rawValue - NSApplication.ModalResponse.alertFirstButtonReturn.rawValue
}

func choose(_ title: String, at start: URL, directory: Bool = true) -> URL? {
    let panel = NSOpenPanel()
    panel.message = title
    panel.canChooseDirectories = directory
    panel.canChooseFiles = !directory
    panel.canCreateDirectories = false
    panel.directoryURL = start
    return panel.runModal() == .OK ? panel.url : nil
}

func waiting(_ title: String, _ info: String, indeterminate: Bool) -> (NSAlert, NSProgressIndicator) {
    let wait = NSAlert()
    wait.messageText = title
    wait.informativeText = info
    let bar = NSProgressIndicator(frame: NSRect(x: 0, y: 0, width: 320, height: 14))
    bar.isIndeterminate = indeterminate
    bar.maxValue = 1
    if indeterminate { bar.startAnimation(nil) }
    wait.accessoryView = bar
    wait.layout()
    wait.window.center()
    wait.window.makeKeyAndOrderFront(nil)
    return (wait, bar)
}

func copying(_ title: String, perform: ((Double) -> Void) throws -> Void) rethrows {
    let (wait, bar) = waiting(title, "請稍候，可能需要幾分鐘。", indeterminate: false)
    defer { wait.window.orderOut(nil) }
    try perform {
        bar.doubleValue = $0
        wait.window.displayIfNeeded()
        _ = RunLoop.current.run(mode: .default, before: Date(timeIntervalSinceNow: 0.002))
    }
}

func settings(_ game: URL, from source: URL?, inventory: Inventory) throws {
    let main = game.appendingPathComponent(mainIni), player = game.appendingPathComponent(playerIni)
    let controls = game.appendingPathComponent("SFOSAVED.DAT")
    let original = try Data(contentsOf: main), playerData = try Data(contentsOf: player)
    var base = Profile(original), local = Profile(playerData)
    let initialDevice = (try? Data(contentsOf: controls)).flatMap(flightDevice)
    let dialog = NSAlert()
    dialog.messageText = "飛行與遊戲設定"
    dialog.informativeText = "請先關閉遊戲。按鍵對應請在遊戲中按 Alt＋J 設定。"
    let view = NSView(frame: NSRect(x: 0, y: 0, width: 385, height: 474))
    var y: CGFloat = 444
    func menu(_ titles: [String], _ selected: Int) -> NSPopUpButton {
        let box = NSPopUpButton(frame: NSRect(x: 0, y: y, width: 365, height: 27), pullsDown: false)
        box.addItems(withTitles: titles)
        box.selectItem(at: selected)
        view.addSubview(box)
        y -= 32
        return box
    }
    let movies = menu(["影片版本　母帶升頻版（預設）", "影片版本　原始母帶版"], try usesSource(game) ? 1 : 0)
    let devices = ["操控裝置　鍵盤", "操控裝置　滑鼠", "操控裝置　搖桿／手把"]
    let device = menu(initialDevice == nil ? devices + ["操控裝置　請在遊戲中按 Alt＋O 設定"] : devices, initialDevice ?? 3)
    device.isEnabled = initialDevice != nil
    var fields: [(NSSlider, String, String)] = []
    for (title, section, key, low, high, initial) in [
        ("通話底色不透明度 %", "WC4_ZH", "RADIO_OPACITY", 0, 100, 55),
        ("滑鼠死區", "MOUSE", "DEAD_ZONE", 0, 10, 2),
        ("搖桿死區", "MAIN", "DEAD_ZONE", 0, 10, 2),
        ("滑鼠轉向行程 %", "MOUSE", "AXIS_LIMIT_PERCENTAGE", 10, 100, 100),
        ("相對移動靈敏度 %", "WC4_ZH", "MOUSE_SENSITIVITY", 25, 200, 100)] {
        let label = NSTextField(labelWithString: title)
        label.frame = NSRect(x: 0, y: y, width: 147, height: 24)
        let slider = NSSlider(value: Double(local.read(section, key, base.read(section, key, initial))),
                              minValue: Double(low), maxValue: Double(high), target: nil, action: nil)
        slider.frame = NSRect(x: 147, y: y, width: 187, height: 24)
        let number = NSTextField(labelWithString: "")
        number.frame = NSRect(x: 340, y: y, width: 45, height: 24)
        let format = NumberFormatter()
        format.maximumFractionDigits = 0
        number.formatter = format
        number.bind(.value, to: slider, withKeyPath: "doubleValue", options: nil)
        for item in [label, slider, number] { view.addSubview(item) }
        fields.append((slider, section, key))
        y -= 32
    }
    func check(_ title: String, _ on: Bool) -> NSButton {
        let box = NSButton(checkboxWithTitle: title, target: nil, action: nil)
        box.frame = NSRect(x: 0, y: y, width: 385, height: 25)
        box.state = on ? .on : .off
        view.addSubview(box)
        y -= 30
        return box
    }
    let wheel = check("滑鼠滾輪控制油門", local.wheel)
    var toggles: [(NSButton, String, String, Bool)] = []
    for (title, section, key, global, initial) in [
        ("滑鼠相對移動（忽略滑鼠死區與行程）", "WC4_ZH", "RELATIVE_MOUSE", false, 0),
        ("反轉滑鼠 Y 軸", "MOUSE", "INVERT_Y_AXIS", false, 0),
        ("啟動時使用全螢幕", "MAIN", "WINDOWED", false, 1),
        ("只在遊戲視窗停用輸入法", "WC4_ZH", "DISABLE_IME", false, 1),
        ("平滑放大介面", "MAIN", "ENABLE_LINEAR_UPSCALING_GUI", true, 1),
        ("平滑放大座艙與儀表", "MAIN", "ENABLE_LINEAR_UPSCALING_COCKPIT_HUD", true, 1),
        ("使用增強版音樂播放", "MAIN", "ENABLE_MUSIC_ENHANCEMENTS", true, 1)] {
        let value = base.read(section, key, initial)
        let box = check(title, ((global ? value : local.read(section, key, value)) == 1) != (key == "WINDOWED"))
        // From the WC3 Wine tests: leaving full screen as a movie starts can hang with it on.
        if source == nil && key == "ENABLE_MUSIC_ENHANCEMENTS" {
            box.title = "使用增強版音樂播放（Wine 版停用）"
            box.state = .off
            box.isEnabled = false
        }
        toggles.append((box, section, key, global))
    }
    dialog.accessoryView = view
    dialog.addButton(withTitle: "套用設定")
    dialog.addButton(withTitle: "取消")
    guard dialog.runModal() == .alertFirstButtonReturn else { return }

    if movies.indexOfSelectedItem == 1 {
        if !fm.fileExists(atPath: game.appendingPathComponent(sourceFolder).path) {
            guard let input = source ?? choose("選擇含 \(sourceFolder) 的原版遊戲資料夾",
                                                   at: fm.homeDirectoryForCurrentUser).map(findGame) else { return }
            guard ask("匯入原始母帶影片？", "請預留 11 GB。影片來自\n\(input.path)", ["匯入", "取消"]) == 0 else { return }
            try copying("正在複製並驗證原始母帶影片") { try inventory.installFilms(input, into: game, progress: $0) }
        }
        try inventory.checkFilms(game)
    }
    base.set("MOVIES", "PATH", (movies.indexOfSelectedItem == 1 ? sourceFolder : upscaledFolder) + "\\")
    for (slider, section, key) in fields { local.set(section, key, Int(slider.doubleValue.rounded())) }
    if !local.wheelSet || (wheel.state == .on) != local.wheel { local.setWheel(wheel.state == .on) }
    for (box, section, key, global) in toggles {
        let value = (box.state == .on) != (key == "WINDOWED") ? 1 : 0
        if global { base.set(section, key, value) } else { local.set(section, key, value) }
    }
    var updated: Data?
    if let initial = initialDevice, initial != device.indexOfSelectedItem {
        let latest = try Data(contentsOf: controls)
        guard flightDevice(latest) == initial else { throw Problem("操控裝置已變更，請重新開啟設定。") }
        updated = try selectDevice(latest, device.indexOfSelectedItem)
    }
    do {
        try base.data.write(to: main, options: .atomic)
        try local.data.write(to: player, options: .atomic)
        try updated?.write(to: controls, options: .atomic)
    } catch {
        try? original.write(to: main, options: .atomic)
        try? playerData.write(to: player, options: .atomic)
        throw error
    }
}

func runCrossOver(_ home: URL) throws {
    let wine = "CrossOver.app/Contents/SharedSupport/CrossOver/bin/wine"
    let homes = [URL(fileURLWithPath: "/Applications"), fm.homeDirectoryForCurrentUser.appendingPathComponent("Applications")]
    guard let runner = homes.map({ $0.appendingPathComponent(wine) }).first(where: { fm.isExecutableFile(atPath: $0.path) }) else {
        throw Problem("找不到 CrossOver.app。請先安裝 CrossOver，並在容器內試跑 30 週年版原作。也可以改選「Wine（免費）」。")
    }
    let inventory = try Inventory(home.appendingPathComponent("Files.tsv"))
    let bottles = fm.homeDirectoryForCurrentUser.appendingPathComponent("Library/Application Support/CrossOver/Bottles")
    let prefs = UserDefaults.standard
    guard let picked = choose("請選擇 CrossOver 容器中的原版 \(gameFolder) 資料夾",
                              at: prefs.url(forKey: "original")?.deletingLastPathComponent() ?? bottles) else { return }
    let source = findGame(picked), drive = try bottleDrive(source)
    let bottle = drive.deletingLastPathComponent().lastPathComponent, game = drive.appendingPathComponent(folder)
    if !fm.fileExists(atPath: game.path) {
        guard ask("建立《銀河飛將 IV》中文副本？",
                  "容器「\(bottle)」\n\(game.path)\n\n請預留 8 GB。原版與原有存檔會保留在原處，不會自動匯入舊存檔。",
                  ["建立副本", "取消"]) == 0 else { return }
        try copying("正在核對並複製遊戲") {
            _ = try inventory.install(source, patchRoot: home.appendingPathComponent("Patch"), drive: drive, progress: $0)
        }
    } else {
        try inventory.check(game)
    }
    prefs.set(source, forKey: "original")
    try gameMenu(game, source: source, inventory: inventory, runner: runner, bottle: bottle)
}

func wineInstall(_ kit: WineKit) throws -> Bool {
    try kit.requireIdle()
    let choice = ask(kit.installed ? "重新安裝 Wine 版" : "安裝 Wine 版",
        "請先確認套件來自可信任的來源。將執行這份安裝腳本，並下載 Wine、DXMT 與相關函式庫。\n\(kit.installer.path)\n\n" +
        "遊戲資料夾請預留 14 GB，GOG 離線安裝檔請預留 32 GB。重裝前請備份存檔。",
        ["選擇遊戲資料夾", "選擇 GOG 安裝檔", "取消"])
    guard choice == 0 || choice == 1,
          let selected = choose(choice == 0 ? "選擇原版的 \(gameFolder) 或上一層資料夾" : "選擇 GOG 的 setup 檔案，請將 .bin 放在同一層",
                                at: fm.homeDirectoryForCurrentUser, directory: choice == 0) else { return false }
    let process = Process()
    process.executableURL = URL(fileURLWithPath: "/bin/bash")
    process.arguments = [kit.installer.path, "--source", selected.path]
    process.currentDirectoryURL = kit.root
    var env = ProcessInfo.processInfo.environment
    env["WC4_GUI"] = "1"
    env["PATH"] = "/usr/bin:/bin:/usr/sbin:/sbin"
    process.environment = env
    let log = kit.root.appendingPathComponent("安裝紀錄.log")
    try Data().write(to: log, options: .atomic)
    let output = try FileHandle(forWritingTo: log)
    defer { try? output.close() }
    process.standardOutput = output
    process.standardError = output
    let (wait, _) = waiting("正在準備 Wine 遊戲環境", "請留意系統與安裝程式的確認視窗。下載和驗證需要幾分鐘。\n\(log.path)", indeterminate: true)
    defer { wait.window.orderOut(nil) }
    try process.run()
    while process.isRunning { _ = RunLoop.current.run(mode: .default, before: Date(timeIntervalSinceNow: 0.15)) }
    guard process.terminationStatus == 0 else {
        throw Problem("安裝未完成。請查看安裝紀錄，分享前請遮住個人資訊。\n\(log.path)")
    }
    return kit.installed
}

func winePlay(_ kit: WineKit, game: URL, args: [String]) throws {
    let task = try kit.process("wine", at: game, args: args)
    let server = try kit.process("wineserver", at: game, args: ["-w"])
    try kit.requireIdle()
    try fm.createDirectory(at: kit.lock, withIntermediateDirectories: false)
    defer { _ = rmdir(kit.lock.path) }
    let log = kit.root.appendingPathComponent("遊戲紀錄.log")
    try Data().write(to: log, options: .atomic)
    let output = try FileHandle(forWritingTo: log)
    defer { try? output.close() }
    for child in [task, server] {
        child.standardOutput = output
        child.standardError = output
        try child.run()
        while child.isRunning { _ = RunLoop.current.run(mode: .default, before: Date(timeIntervalSinceNow: 0.2)) }
    }
    if task.terminationStatus != 0 {
        throw Problem("Wine 回傳 \(task.terminationStatus)。請查看遊戲紀錄。\n\(log.path)")
    }
}

func runWine(_ home: URL) throws {
    guard #available(macOS 15, *) else { throw Problem("Wine 版需要 macOS 15 以上。") }
    let kit = WineKit(root: home)
    guard kit.available else { throw Problem("找不到 1_安裝.command 和 runtime，請完整解壓縮套件，並和 WC4-ZH.app 放在一起。") }
    try kit.requireIdle()
    if !kit.installed { guard try wineInstall(kit) else { return } }
    while true {
        do {
            let inventory = try kit.inventory()
            try inventory.check(kit.game)
            try gameMenu(kit.game, source: nil, inventory: inventory, wine: kit)
            return
        } catch let problem as Problem where !kit.ready {
            let option = ask("Wine 副本需要檢查", problem.message, ["關閉", "開啟資料夾", "重新安裝"])
            if option == 1 { NSWorkspace.shared.open(kit.root) }
            guard option == 2, try wineInstall(kit) else { return }
        }
    }
}

extension WineKit {
    var ready: Bool { (try? inventory().check(game)) != nil }
}

func gameMenu(_ game: URL, source: URL?, inventory: Inventory, wine: WineKit? = nil,
              runner: URL? = nil, bottle: String? = nil) throws {
    let cheat = NSButton(checkboxWithTitle: "啟用原版密技（僅限本次）", target: nil, action: nil)
    cheat.sizeToFit()
    while true {
        try wine?.requireIdle()
        let menu = NSAlert()
        menu.messageText = appName
        menu.informativeText = (bottle.map { "CrossOver 容器「\($0)」" } ?? "Wine  ·  \(game.lastPathComponent)") +
            "\n有存檔時，遊戲會先開啟「值勤名冊」讓你讀取進度。"
        menu.accessoryView = cheat
        let names = ["開始遊戲", "開啟副本", "飛行與遊戲設定"] + (wine == nil ? [] : ["啟動英文版", "重新安裝"])
        for title in names + ["離開"] { menu.addButton(withTitle: title) }
        let action = menu.runModal().rawValue - NSApplication.ModalResponse.alertFirstButtonReturn.rawValue
        switch action {
        case 0:
            if try usesSource(game) { try inventory.checkFilms(game) }
            let args = launchArguments(bottle: bottle, cheats: cheat.state == .on)
            if let kit = wine { try winePlay(kit, game: game, args: args); return }
            let process = Process()
            process.executableURL = runner
            process.currentDirectoryURL = game
            process.arguments = args
            try process.run()
            for _ in 0..<20 where process.isRunning { Thread.sleep(forTimeInterval: 0.1) }
            if !process.isRunning && process.terminationStatus != 0 {
                throw Problem("CrossOver 回傳 \(process.terminationStatus)。請依 README.txt 的手動啟動方式測試。")
            }
            return
        case 1: NSWorkspace.shared.open(game)
        case 2:
            if let kit = wine {
                try kit.requireIdle()
                try fm.createDirectory(at: kit.lock, withIntermediateDirectories: false)
            }
            defer { if let kit = wine { _ = rmdir(kit.lock.path) } }
            try settings(game, from: source, inventory: inventory)
        case 3 where wine != nil:
            let kit = wine!
            try verify(kit.english.appendingPathComponent(exe), inventory.game[exe]!)
            try verify(kit.english.appendingPathComponent(dll), inventory.game[dll]!)
            try winePlay(kit, game: kit.english, args: launchArguments(bottle: nil, cheats: false))
            return
        case 4 where wine != nil:
            if try wineInstall(wine!) { try inventory.check(game) }
        default: return
        }
    }
}

// macOS runs a quarantined app from a random read-only place, away from its folder. Ask once in that case.
func findKit() -> URL? {
    func complete(_ url: URL) -> Bool {
        ["Files.tsv", "Patch"].allSatisfy { fm.fileExists(atPath: url.appendingPathComponent($0).path) }
    }
    let beside = Bundle.main.bundleURL.deletingLastPathComponent(), prefs = UserDefaults.standard
    if complete(beside) { return beside }
    if let saved = prefs.url(forKey: "kit-" + version), complete(saved) { return saved }
    while let picked = choose("請選擇解壓縮後的資料夾，裡面有 Files.tsv 和 Patch", at: fm.homeDirectoryForCurrentUser) {
        if complete(picked) { prefs.set(picked, forKey: "kit-" + version); return picked }
        if ask("這個資料夾不完整", "找不到 Files.tsv 或 Patch。\n\(picked.path)", ["重新選擇", "取消"]) != 0 { break }
    }
    return nil
}

func run() throws {
    guard let home = findKit() else { return }
    switch ask(appName, "選擇執行環境。兩種模式各自保留遊戲副本、設定與存檔。", ["Wine（免費）", "CrossOver", "離開"]) {
    case 0: try runWine(home)
    case 1: try runCrossOver(home)
    default: return
    }
}

let app = NSApplication.shared
app.setActivationPolicy(.regular)
app.activate(ignoringOtherApps: true)
do { try run() }
catch { _ = ask("無法完成操作", error.localizedDescription, ["關閉"]) }
