import Foundation

@main
struct Test {
    static func reject(_ action: () throws -> Void) {
        do { try action(); fatalError("Unexpected success") } catch {}
    }
    static func write(_ data: Data, _ url: URL) throws {
        try fm.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try data.write(to: url)
    }
    static func main() throws {
        let base = fm.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        try fm.createDirectory(at: base, withIntermediateDirectories: false)
        defer { try? fm.removeItem(at: base) }

        // ---- A store install inside a CrossOver bottle, made of stand-in files.
        let drive = base.appendingPathComponent("測試 Bottle/drive_c")
        let store = drive.appendingPathComponent("Games/Wing Commander IV"), source = store.appendingPathComponent(gameFolder)
        let patch = base.appendingPathComponent("Patch"), manifest = base.appendingPathComponent("Files.tsv")
        let mainText = "; \u{e9} 註解\r\n[MAIN]\r\nUAC_AWARE=2\r\nENABLE_MUSIC_ENHANCEMENTS=1\r\nWINDOWED=0\r\n[MOVIES]\r\nPATH=Other\\\r\nEXT=avi\r\n"
        let playerText = "[MAIN]\r\nWINDOWED=0\r\nDEAD_ZONE=1\r\n[MOUSE]\r\nDEAD_ZONE=2\r\nMOUSE_WHEEL_UP=18\r\n"
        var list = ""
        func add(_ kind: String, _ root: URL, _ name: String, _ data: Data, _ path: String? = nil, settings: Bool = false) throws {
            let url = root.appendingPathComponent(name)
            try write(data, url)
            list += "\(kind)\t\(path ?? name)\t\(settings ? "-" : try digest(url))\t\(data.count)\n"
        }
        for name in [exe, dll, "Data/test.iff", "Xanlib.dll"] { try add("game", source, name, Data("game \(name)".utf8)) }
        try add("game", source, mainIni, Data(mainText.utf8), settings: true)
        try add("game", source, playerIni, Data(playerText.utf8), settings: true)
        try add("game", source, "WC4.CFG", Data(repeating: 7, count: 137), settings: true)
        try add("game", source, "controllers/presets/045e0b12_XboxOne_Default.joy", Data("joy".utf8), settings: true)
        let srt = "subtitles/sc_1.en.srt"
        for name in [dll, "zh-TW/fonts/font.ttf", upscaledFolder + "/" + srt, upscaledFolder + "/subtitles/new.en.srt"] {
            try add("patch", patch, name, Data("patch \(name)".utf8))
        }
        for name in ["SC_1.mp4", srt] {
            try add("source", source, sourceFolder + "/" + name, Data("film \(name)".utf8))
        }
        try Data(list.utf8).write(to: manifest)
        reject { _ = try Inventory(manifest) }
        let inv = try Inventory(manifest, expected: digest(manifest))
        for bad in ["game\t../x\t-\t1\n", "game\t/x\t-\t1\n", "other\tx\t-\t1\n", "game\tx\t-\n"] {
            let url = base.appendingPathComponent("bad.tsv")
            try Data((list + bad).utf8).write(to: url)
            reject { _ = try Inventory(url, expected: digest(url)) }
        }
        precondition(findGame(store).path == source.path && findGame(source).path == source.path)
        let found = try bottleDrive(source)
        precondition(found.path == drive.resolvingSymlinksInPath().path)
        reject { _ = try bottleDrive(base) }

        func install() throws -> URL { try inv.install(source, patchRoot: patch, drive: drive) { _ in } }
        let asset = source.appendingPathComponent("Data/test.iff"), good = try Data(contentsOf: asset)
        try Data("bad".utf8).write(to: asset)
        reject { _ = try install() }
        let left = try fm.contentsOfDirectory(atPath: drive.path)
        precondition(left == ["Games"], "a failed install must leave nothing behind")
        try good.write(to: asset)
        let copy = try install()
        reject { _ = try install() }
        try inv.check(copy)

        // ---- Settings of a new copy. The original stays as it was.
        func bytes(_ name: String, in folder: URL) throws -> Data { try Data(contentsOf: folder.appendingPathComponent(name)) }
        let main = try bytes(mainIni, in: copy), player = try bytes(playerIni, in: copy), config = try bytes("WC4.CFG", in: copy)
        precondition(main == Data(mainText.replacingOccurrences(of: "UAC_AWARE=2", with: "UAC_AWARE=0")
            .replacingOccurrences(of: "PATH=Other\\", with: "PATH=Master_FMVs_Upscaled\\")
            .replacingOccurrences(of: "EXT=avi", with: "EXT=mp4").utf8))
        let profile = Profile(player)
        precondition(profile.read("MAIN", "WINDOWED", 0) == 1 && profile.read("MAIN", "DEAD_ZONE", 0) == 1)
        precondition(profile.wheelSet && profile.wheel && profile.read("MOUSE_SPACE", "MOUSE_WHEEL_UP", 0) == 18)
        precondition(config.count == 137 && Array(config[0x71...0x7A]) == [7, 0, 0, 0, 0, 1, 0, 0, 0, 7])
        let originals = try (bytes(mainIni, in: source), bytes(playerIni, in: source), bytes("WC4.CFG", in: source))
        precondition(originals.0 == Data(mainText.utf8) && originals.1 == Data(playerText.utf8) && originals.2 == Data(repeating: 7, count: 137))
        precondition(fm.fileExists(atPath: copy.appendingPathComponent("controllers/presets/045e0b13_XboxBluetooth_Default.joy").path))
        let index = copy.appendingPathComponent("WSG_NDX.WSG"), indexHash = try digest(index)
        // SHA-256 of the untouched file in the GOG release.
        precondition(indexHash == "69d6ceae1dea1366d64d90e17157ad3f6e6bb9a3d8f1830e078978c0820664d3")

        // ---- The source movies.
        let before = try usesSource(copy)
        precondition(!before)
        reject { try inv.checkFilms(copy) }
        try inv.installFilms(source, into: copy) { _ in }
        try inv.checkFilms(copy)
        reject { try inv.installFilms(source, into: copy) { _ in } }
        let films = copy.appendingPathComponent(sourceFolder)
        let subtitles = try (bytes(srt, in: films), bytes("subtitles/new.en.srt", in: films))
        precondition(subtitles.0 == Data("patch \(upscaledFolder)/\(srt)".utf8) && subtitles.1.starts(with: Data("patch".utf8)))
        try Data("x".utf8).write(to: films.appendingPathComponent("SC_1.mp4"))
        reject { try inv.checkFilms(copy) }
        var movies = Profile(main)
        movies.set("MOVIES", "PATH", sourceFolder + "\\")
        try movies.data.write(to: copy.appendingPathComponent(mainIni))
        let after = try usesSource(copy)
        precondition(after)
        try Data().write(to: copy.appendingPathComponent(dll))
        reject { try inv.check(copy) }

        // ---- Player settings.
        var edit = Profile(Data("[MAIN]\r\nDEAD_ZONE=3 ; note\r\n[MOUSE]\r\nDEAD_ZONE=1\r\n".utf8))
        edit.set("MOUSE", "DEAD_ZONE", 0)
        edit.set("WC4_ZH", "RELATIVE_MOUSE", 1)
        edit.set("WC4_ZH", "MOUSE_SENSITIVITY", 75)
        precondition(!edit.wheelSet && edit.wheel)
        edit.setWheel(false)
        let saved = Profile(edit.data)
        precondition(saved.wheelSet && !saved.wheel)
        precondition(saved.read("MAIN", "DEAD_ZONE", 9) == 3 && saved.read("MOUSE", "DEAD_ZONE", 9) == 0)
        precondition(saved.read("WC4_ZH", "RELATIVE_MOUSE", 0) == 1 && saved.read("WC4_ZH", "MOUSE_SENSITIVITY", 100) == 75)
        var options = Data(count: 128)
        options[4] = 1
        options[20] = 1
        let stick = try selectDevice(options, 2)
        precondition(flightDevice(options) == 1 && flightDevice(stick) == 2 && stick[4] == 0 && stick[8] == 1 && stick[20] == 1)
        precondition(flightDevice(Data(count: 128)) == nil)
        reject { _ = try selectDevice(Data(count: 127), 1) }
        precondition(launchArguments(bottle: "測試 Bottle", cheats: true) ==
            ["--bottle", "測試 Bottle", "--cx-app", "C:\\\(folder)\\wc4dvd.exe", "-L0", "-chicken"])
        precondition(launchArguments(bottle: nil, cheats: false) == ["wc4dvd.exe", "-L0"])
        print("PASS: install, rollback, settings, movies, tamper checks and arguments")

        // ---- The Wine kit, with a stand-in for Wine.
        let kit = WineKit(root: base.appendingPathComponent("Wine 測試"))
        precondition(!kit.available && !kit.installed)
        try write(Data(), kit.installer)
        try write(Data(), kit.root.appendingPathComponent("runtime/tools/env.sh"))
        try write(Data("game wc4dvd.exe".utf8), kit.game.appendingPathComponent(exe))
        precondition(kit.available && kit.installed && kit.game.lastPathComponent == folder)
        try fm.copyItem(at: manifest, to: kit.root.appendingPathComponent("Files.tsv"))
        let fixed = Data("fixed".utf8)
        try write(fixed, kit.game.appendingPathComponent("Xanlib.dll"))
        let sum = try digest(kit.game.appendingPathComponent("Xanlib.dll")), exeSum = inv.game[exe]!
        try write(Data("wc4dvd.exe\t223\t\(exeSum)\nXanlib.dll\t223\t\(sum)\n".utf8), kit.root.appendingPathComponent("runtime/tools/nx.tsv"))
        for name in inv.patch.keys { try write(Data("patch \(name)".utf8), kit.game.appendingPathComponent(name)) }
        let wineInventory = try kit.inventory(expected: digest(manifest))
        try wineInventory.check(kit.game)
        try write(Data("unfixed".utf8), kit.game.appendingPathComponent("Xanlib.dll"))
        reject { try wineInventory.check(kit.game) }
        try fm.createDirectory(at: kit.lock, withIntermediateDirectories: false)
        reject { try kit.requireIdle() }
        try fm.removeItem(at: kit.lock)
        try kit.requireIdle()
        reject { _ = try kit.process("wine", at: kit.game, args: []) }
        let fake = kit.engine.appendingPathComponent("wswine.bundle/bin/wine")
        try write(Data("#!/bin/bash\nprintf '%s\\n' \"$WINEPREFIX\" \"$DXMT_LOG_PATH\" \"$PWD\" \"$@\" > invocation.txt\n".utf8), fake)
        try fm.setAttributes([.posixPermissions: 0o755], ofItemAtPath: fake.path)
        let args = launchArguments(bottle: nil, cheats: true)
        let process = try kit.process("wine", at: kit.game, args: args)
        try process.run()
        process.waitUntilExit()
        let lines = try String(contentsOf: kit.game.appendingPathComponent("invocation.txt"), encoding: .utf8).split(separator: "\n").map(String.init)
        precondition(process.terminationStatus == 0 && lines.count == 6 && lines[0] == kit.prefix.path && lines[1] == "none")
        precondition(lines[2].hasSuffix(folder) && Array(lines[3...]) == ["wc4dvd.exe", "-L0", "-chicken"])
        print("PASS: Wine kit, compatibility list, lock and launch environment")
    }
}
