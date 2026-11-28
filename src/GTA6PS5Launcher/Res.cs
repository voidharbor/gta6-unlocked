using System.Drawing;
using System.IO;

namespace Gta6Ps5Launcher
{
    // Files built into the exe so it runs on its own.
    internal static class Res
    {
        static byte[] Load(string name)
        {
            using (var s = typeof(Res).Assembly.GetManifestResourceStream(name))
            {
                if (s == null) throw new FileNotFoundException("Missing built-in file " + name);
                var ms = new MemoryStream();
                s.CopyTo(ms);
                return ms.ToArray();
            }
        }

        public static byte[] VeyraChainMax() => Load("veyra-2.1.9-chain-max.v1");
        public static byte[] VeyraMigration() => Load("veyra-2.1.9-migration-from-1.4.4.v1");

        public static Icon AppIcon() => new Icon(new MemoryStream(Load("icon-a.ico")));

        public static Bitmap IconBitmap(int size)
        {
            using (var icon = new Icon(new MemoryStream(Load("icon-a.ico")), size, size))
                return icon.ToBitmap();
        }
    }
}
