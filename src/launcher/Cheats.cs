using System;
using System.IO;

// Original cheats only. Offsets and keys were read from wc4dvd.exe and tried in flight:
//   -chicken       0x46FBBA  enables Ctrl+W (0x44BBC0) and Ctrl+Alt+W (0x44BB0F)
//   SFOSAVED.DAT   the in-flight Alt+O options, 0x28 collisions off, 0x2C invulnerable
internal static partial class Installation
{
    internal sealed class FlightOptions
    {
        internal bool NoCollisions, Invulnerable;

        internal FlightOptions(string game)
        {
            var data = File.ReadAllBytes(Path.Combine(game, Options));
            if (data.Length < 128) throw new InvalidDataException("SFOSAVED.DAT 格式不符。請在飛行中按 Alt＋O 重新儲存設定。");
            NoCollisions = BitConverter.ToInt32(data, 0x28) != 0;
            Invulnerable = BitConverter.ToInt32(data, 0x2C) != 0;
        }

        internal void Save(string game)
        {
            string path = Path.Combine(game, Options);
            var data = File.ReadAllBytes(path);
            BitConverter.GetBytes(NoCollisions ? 1 : 0).CopyTo(data, 0x28);
            BitConverter.GetBytes(Invulnerable ? 1 : 0).CopyTo(data, 0x2C);
            Replace(path, data);
        }
    }

    internal static string Arguments(bool cheatKeys) { return cheatKeys ? "-L0 -chicken" : "-L0"; }
}
