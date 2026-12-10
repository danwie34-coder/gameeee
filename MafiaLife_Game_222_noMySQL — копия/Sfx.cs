using System;
using System.IO;
using System.Media;

namespace MafiaLife
{
    // Короткие звуки, которые создаются прямо в программе
    public static class Sfx
    {
        public static bool Enabled = true;
        private static SoundPlayer? player;

        public static void Beep(int freq, int ms, string wave = "square")
        {
            if (!Enabled) return;
            try
            {
                const int rate = 22050;
                int count = rate * ms / 1000;
                var stream = new MemoryStream();
                var w = new BinaryWriter(stream);
                w.Write(new[] { 'R', 'I', 'F', 'F' });
                w.Write(36 + count * 2);
                w.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
                w.Write(16);
                w.Write((short)1);
                w.Write((short)1);
                w.Write(rate);
                w.Write(rate * 2);
                w.Write((short)2);
                w.Write((short)16);
                w.Write(new[] { 'd', 'a', 't', 'a' });
                w.Write(count * 2);
                for (int i = 0; i < count; i++)
                {
                    double phase = (double)i * freq / rate % 1.0;
                    double v = wave == "saw" ? phase * 2 - 1
                             : wave == "sine" ? Math.Sin(phase * 2 * Math.PI)
                             : (phase < 0.5 ? 1 : -1);
                    double envelope = 1.0 - (double)i / count;
                    w.Write((short)(v * envelope * 7000));
                }
                w.Flush();
                stream.Position = 0;
                player?.Dispose();
                player = new SoundPlayer(stream);
                player.Play();
            }
            catch (Exception)
            {
                // Звук не обязателен: если устройства нет, игра идёт без него
            }
        }
    }
}
