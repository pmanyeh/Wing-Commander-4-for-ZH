import Foundation
import CryptoKit

struct Problem: LocalizedError {
    let message: String
    init(_ text: String) { message = text }
    var errorDescription: String? { message }
}

let fm = FileManager.default
let version = "0.9.0-beta16"
let folder = "WC4-ZH-" + version
// Written by tools/package_mac.py --pin after each Windows build, before the arm64 build.
let manifestHash = "fd45133231d6638271113c0991e34c963cb2d987de042fbbc632106b43082843"
let gameFolder = "WC4_Enhanced", exe = "wc4dvd.exe", dll = "dwrap.dll"
let mainIni = "wc4w_en.ini", playerIni = "wc4w_en_ingame.ini"
let upscaledFolder = "Master_FMVs_Upscaled", sourceFolder = "Master_FMVs_Source"

func digest(_ url: URL) throws -> String {
    let file = try FileHandle(forReadingFrom: url)
    defer { try? file.close() }
    var sha = SHA256()
    while let block = try file.read(upToCount: 1024 * 1024), !block.isEmpty { sha.update(data: block) }
    return sha.finalize().map { String(format: "%02x", $0) }.joined()
}

func verify(_ url: URL, _ hash: String) throws {
    guard fm.fileExists(atPath: url.path) else { throw Problem("缺少檔案。\n\(url.path)") }
    let info = try url.resourceValues(forKeys: [.isRegularFileKey, .isSymbolicLinkKey])
    guard info.isRegularFile == true, info.isSymbolicLink != true, try hash == "-" || digest(url) == hash else {
        throw Problem("檔案版本不符或已修改。\n\(url.path)")
    }
}

// Files.tsv is the launcher's own list: kind, path, SHA-256 ("-" for settings) and size.
struct Inventory {
    var game = [String: String]()
    var patch = [String: String]()
    private var films: [(name: String, hash: String, size: Int)] = []

    init(_ manifest: URL, expected: String = manifestHash) throws {
        try verify(manifest, expected)
        for line in try String(contentsOf: manifest, encoding: .utf8).split(separator: "\n") {
            let cols = line.split(separator: "\t").map(String.init)
            guard cols.count == 4, let size = Int(cols[3]), size >= 0, !cols[1].hasPrefix("/"),
                  !cols[1].split(separator: "/").contains("..") else {
                throw Problem("清單格式有誤，請重新解壓縮。")
            }
            switch cols[0] {
            case "game": game[cols[1]] = cols[2]
            case "patch": patch[cols[1]] = cols[2]
            case "source" where cols[1].hasPrefix(sourceFolder + "/"):
                films.append((String(cols[1].dropFirst(sourceFolder.count + 1)), cols[2], size))
            default: throw Problem("清單格式有誤，請重新解壓縮。")
            }
        }
        guard game[exe] != nil, game[dll] != nil, patch[dll] != nil else { throw Problem("清單不完整。") }
    }

    func check(_ copy: URL) throws {
        try verify(copy.appendingPathComponent(exe), game[exe]!)
        for (name, hash) in patch { try verify(copy.appendingPathComponent(name), hash) }
    }

    func checkFilms(_ game: URL) throws {
        let dir = game.appendingPathComponent(sourceFolder)
        guard !films.isEmpty, fm.fileExists(atPath: dir.path) else {
            throw Problem("找不到原始母帶影片，請重新匯入或切回升頻版。")
        }
        for file in films where file.name.lowercased().hasSuffix(".mp4") {
            let url = dir.appendingPathComponent(file.name)
            guard fm.fileExists(atPath: url.path),
                  try url.resourceValues(forKeys: [.fileSizeKey]).fileSize == file.size else {
                throw Problem("原始母帶影片不完整，請先切回升頻版。\n\(url.path)")
            }
        }
    }

    // Both sets share names and sound in WC4, so no branches are swapped as in WC3.
    // Chinese subtitles come from the copy, which also has some the source set lacks.
    func installFilms(_ source: URL, into game: URL, progress: (Double) -> Void) throws {
        let dest = game.appendingPathComponent(sourceFolder)
        guard !films.isEmpty, !fm.fileExists(atPath: dest.path) else {
            throw Problem("清單不完整或已有原始母帶資料夾，未覆寫檔案。")
        }
        let stage = game.appendingPathComponent(".source-\(UUID().uuidString)")
        try fm.createDirectory(at: stage, withIntermediateDirectories: false)
        do {
            let total = films.reduce(0) { $0 + $1.size }
            var done = 0
            for (i, file) in films.enumerated() where patch[upscaledFolder + "/" + file.name] == nil {
                let to = stage.appendingPathComponent(file.name)
                try fm.createDirectory(at: to.deletingLastPathComponent(), withIntermediateDirectories: true)
                try fm.copyItem(at: source.appendingPathComponent(sourceFolder + "/" + file.name), to: to)
                try verify(to, file.hash)
                done += file.size
                if i % 10 == 0 { progress(Double(done) / Double(max(1, total))) }
            }
            for (name, hash) in patch where name.hasPrefix(upscaledFolder + "/") {
                let to = stage.appendingPathComponent(String(name.dropFirst(upscaledFolder.count + 1)))
                try fm.createDirectory(at: to.deletingLastPathComponent(), withIntermediateDirectories: true)
                try fm.copyItem(at: game.appendingPathComponent(name), to: to)
                try verify(to, hash)
            }
            try fm.moveItem(at: stage, to: dest)
            progress(1)
        } catch {
            try? fm.removeItem(at: stage)
            throw error
        }
    }

    func install(_ source: URL, patchRoot: URL, drive: URL, progress: (Double) -> Void) throws -> URL {
        let destination = drive.appendingPathComponent(folder)
        guard !fm.fileExists(atPath: destination.path), source != drive, !drive.path.hasPrefix(source.path + "/") else {
            throw Problem("已有中文副本或路徑重疊，未覆寫任何檔案。")
        }
        for name in [exe, dll] { try verify(source.appendingPathComponent(name), game[name]!) }
        for (name, hash) in patch { try verify(patchRoot.appendingPathComponent(name), hash) }
        let work = drive.appendingPathComponent(".wc4-\(UUID().uuidString)")
        try fm.createDirectory(at: work, withIntermediateDirectories: false)
        do {
            let files = game.merging(patch) { _, new in new }
            for (i, pair) in files.enumerated() {
                let (name, hash) = pair
                let from = (patch[name] == nil ? source : patchRoot).appendingPathComponent(name)
                let to = work.appendingPathComponent(name)
                try fm.createDirectory(at: to.deletingLastPathComponent(), withIntermediateDirectories: true)
                try fm.copyItem(at: from, to: to)
                try verify(to, hash)
                if hash == "-" { try fm.setAttributes([.posixPermissions: 0o644], ofItemAtPath: to.path) }
                if i % 20 == 0 { progress(Double(i) / Double(files.count)) }
            }
            try configure(work)
            try blankIndex().write(to: work.appendingPathComponent("WSG_NDX.WSG"))
            try check(work)
            try fm.moveItem(at: work, to: destination)
            progress(1)
            return destination
        } catch {
            try? fm.removeItem(at: work)
            throw error
        }
    }
}

// The same starting point as the Windows launcher's Preferences(), but windowed.
func configure(_ game: URL) throws {
    func edit(_ name: String, _ change: (inout Profile) -> Void) throws {
        let url = game.appendingPathComponent(name)
        var profile = Profile(try Data(contentsOf: url))
        change(&profile)
        try profile.data.write(to: url, options: .atomic)
    }
    try edit(mainIni) {
        $0.set("MAIN", "UAC_AWARE", "0")
        $0.set("MOVIES", "PATH", upscaledFolder + "\\")
        $0.set("MOVIES", "EXT", "mp4")
    }
    try edit(playerIni) {
        $0.set("MAIN", "WINDOWED", "1")
        if !$0.wheelSet { $0.setWheel(true) }
    }
    // 0x72 is the language (0 English, which carries the Chinese text), 0x76 the movie subtitles.
    let config = game.appendingPathComponent("WC4.CFG")
    var data = try Data(contentsOf: config)
    guard data.count >= 0x7A else { throw Problem("WC4.CFG 格式不符，請先確認原版完整。") }
    data.replaceSubrange(0x72..<0x7A, with: [0, 0, 0, 0, 1, 0, 0, 0])
    try data.write(to: config, options: .atomic)
    // macOS reports an Xbox One pad on Bluetooth under another product number.
    let presets = game.appendingPathComponent("controllers/presets")
    let usb = presets.appendingPathComponent("045e0b12_XboxOne_Default.joy")
    let bluetooth = presets.appendingPathComponent("045e0b13_XboxBluetooth_Default.joy")
    if fm.fileExists(atPath: usb.path) && !fm.fileExists(atPath: bluetooth.path) { try fm.copyItem(at: usb, to: bluetooth) }
}

// Identical to the untouched WSG_NDX.WSG that ships with the game.
func blankIndex() -> Data {
    let slots = 104, row = 52, size = 24 + slots * row
    var data = Data(count: size)
    data.replaceSubrange(0..<4, with: Data("FORM".utf8))
    data[6] = UInt8((size - 8) >> 8)
    data[7] = UInt8((size - 8) & 255)
    data.replaceSubrange(8..<16, with: Data("SAVEINFO".utf8))
    data[19] = 4
    data[20] = 9
    for i in 0..<slots {
        data[24 + i * row] = UInt8(i)
        data[24 + i * row + 7] = 44
    }
    let name = Data("Current Mission".utf8), at = 24 + 102 * row + 8
    data.replaceSubrange(at..<at + name.count, with: name)
    return data
}

func bottleDrive(_ source: URL) throws -> URL {
    var path = source.resolvingSymlinksInPath()
    while path.path != "/" {
        if path.lastPathComponent == "drive_c" { return path }
        path.deleteLastPathComponent()
    }
    throw Problem("請從 CrossOver 的「Open C: Drive」找到原版的 \(gameFolder) 資料夾。")
}

// Accept the game folder itself or the store folder above it.
func findGame(_ picked: URL) -> URL {
    let inner = picked.appendingPathComponent(gameFolder)
    return fm.fileExists(atPath: inner.appendingPathComponent(exe).path) ? inner : picked
}

// Preserve original bytes in comments, including non-UTF8 Windows encodings.
struct Profile {
    private var lines: [Data]
    init(_ data: Data) {
        lines = data.split(separator: 10, omittingEmptySubsequences: false).map { Data($0) }
    }
    var data: Data { Data(lines.joined(separator: [UInt8(10)])) }
    private func plain(_ i: Int) -> String {
        String(decoding: lines[i].prefix { $0 != 59 }, as: UTF8.self).trimmingCharacters(in: .whitespacesAndNewlines)
    }
    private func locate(_ section: String, _ key: String) -> (key: Int?, section: Int?) {
        var header: Int?
        for i in lines.indices {
            let s = plain(i).uppercased()
            if s.hasPrefix("[") {
                if header != nil { break }
                if s == "[\(section)]" { header = i }
            } else if header != nil && s.contains("=") &&
                        s.prefix(while: { $0 != "=" }).trimmingCharacters(in: .whitespaces) == key {
                return (i, header)
            }
        }
        return (nil, header)
    }
    func text(_ section: String, _ key: String) -> String? {
        guard let i = locate(section, key).key else { return nil }
        let s = plain(i)
        return s[s.index(after: s.firstIndex(of: "=")!)...].trimmingCharacters(in: .whitespaces)
    }
    func read(_ section: String, _ key: String, _ fallback: Int) -> Int { text(section, key).flatMap { Int($0) } ?? fallback }
    mutating func set(_ section: String, _ key: String, _ value: String) {
        let found = locate(section, key), next = Data("\(key)=\(value)\r".utf8)
        if let i = found.key { lines[i] = next }
        else if let i = found.section { lines.insert(next, at: i + 1) }
        else { lines += [Data("[\(section)]\r".utf8), next, Data()] }
    }
    mutating func set(_ section: String, _ key: String, _ value: Int) { set(section, key, String(value)) }

    // The release puts the wheel under [MOUSE], but the patch reads [MOUSE_SPACE].
    // 18 and 19 are its actions for more and less throttle.
    var wheelSet: Bool { text("MOUSE_SPACE", "MOUSE_WHEEL_UP") != nil || text("MOUSE_SPACE", "MOUSE_WHEEL_DOWN") != nil }
    var wheel: Bool { !wheelSet || read("MOUSE_SPACE", "MOUSE_WHEEL_UP", 0) == 18 && read("MOUSE_SPACE", "MOUSE_WHEEL_DOWN", 0) == 19 }
    mutating func setWheel(_ on: Bool) {
        set("MOUSE_SPACE", "MOUSE_WHEEL_DOWN", on ? 19 : 0)
        set("MOUSE_SPACE", "MOUSE_WHEEL_UP", on ? 18 : 0)
    }
}

func usesSource(_ game: URL) throws -> Bool {
    let path = Profile(try Data(contentsOf: game.appendingPathComponent(mainIni))).text("MOVIES", "PATH") ?? ""
    return path.lowercased().hasPrefix(sourceFolder.lowercased())
}

// The first five DWORDs are keyboard, mouse, joystick, Thrustmaster and FS Pro. One of them is set.
func flightDevice(_ data: Data) -> Int? {
    guard data.count >= 128 else { return nil }
    let flags = (0..<20).filter { data[$0] != 0 }
    guard flags.count == 1, let i = flags.first, i % 4 == 0, data[i] == 1 else { return nil }
    return min(i / 4, 2)
}

func selectDevice(_ data: Data, _ device: Int) throws -> Data {
    guard let current = flightDevice(data), (0...2).contains(device) else {
        throw Problem("無法辨識操控裝置設定，請在遊戲中按 Alt＋O 調整。")
    }
    if current == device { return data }
    var result = data
    result.replaceSubrange(0..<20, with: Data(count: 20))
    result[device * 4] = 1
    return result
}

// WC4 cannot load a save from the command line: with saves present it opens the duty roster.
// The movie folder stays in the ini, since -chicken turns /movies_path= into the game's own -m.
func launchArguments(bottle: String?, cheats: Bool) -> [String] {
    (bottle.map { ["--bottle", $0, "--cx-app", "C:\\\(folder)\\\(exe)"] } ?? [exe]) + ["-L0"] + (cheats ? ["-chicken"] : [])
}

// The Wine installer sets NX flags in private copies only. Its list of results is the
// one place with those hashes. Keep the original inventory strict for CrossOver.
struct WineKit {
    let root: URL
    var prefix: URL { root.appendingPathComponent("prefix") }
    var drive: URL { prefix.appendingPathComponent("drive_c") }
    var engine: URL { root.appendingPathComponent("runtime/wine/sk10") }
    var english: URL { drive.appendingPathComponent("GOG Games/Wing Commander IV/\(gameFolder)") }
    var installer: URL { root.appendingPathComponent("1_安裝.command") }
    var lock: URL { root.appendingPathComponent(".install-lock") }
    var game: URL { drive.appendingPathComponent(folder) }
    var installed: Bool { fm.fileExists(atPath: game.appendingPathComponent(exe).path) }
    var available: Bool {
        fm.fileExists(atPath: installer.path) && fm.fileExists(atPath: root.appendingPathComponent("runtime/tools/env.sh").path)
    }
    func requireIdle() throws {
        if fm.fileExists(atPath: lock.path) {
            throw Problem("遊戲或安裝程式仍在執行。若上次操作中斷，請看 README.txt 的「安裝中斷」。")
        }
    }
    func inventory(expected: String = manifestHash) throws -> Inventory {
        var inv = try Inventory(root.appendingPathComponent("Files.tsv"), expected: expected)
        let list = try String(contentsOf: root.appendingPathComponent("runtime/tools/nx.tsv"), encoding: .utf8)
        for line in list.split(separator: "\n") {
            let cols = line.split(separator: "\t").map(String.init)
            guard cols.count == 3, inv.game[cols[0]] != nil else { throw Problem("nx.tsv 格式有誤，請重新解壓縮。") }
            // check() covers the program and everything listed under patch.
            if cols[0] == exe { inv.game[exe] = cols[2] } else { inv.patch[cols[0]] = cols[2] }
        }
        return inv
    }
    func process(_ tool: String, at directory: URL, args: [String]) throws -> Process {
        let bin = engine.appendingPathComponent("wswine.bundle/bin"), program = bin.appendingPathComponent(tool)
        guard fm.isExecutableFile(atPath: program.path) else { throw Problem("找不到 Wine 引擎，請重新安裝。\n\(program.path)") }
        var env = ProcessInfo.processInfo.environment
        env["WINEPREFIX"] = prefix.path
        env["WINEDLLOVERRIDES"] = "mscoree,mshtml="
        env["WINEDEBUG"] = "-all"
        env["DXMT_LOG_PATH"] = "none"
        env["DYLD_FALLBACK_LIBRARY_PATH"] = engine.appendingPathComponent("libs").path + ":/usr/lib"
        env["PATH"] = bin.path + ":" + (env["PATH"] ?? "/usr/bin:/bin")
        let task = Process()
        task.executableURL = program
        task.arguments = args
        task.currentDirectoryURL = directory
        task.environment = env
        return task
    }
}
