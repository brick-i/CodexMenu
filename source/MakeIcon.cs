using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

static class MakeIcon {
    static void Main(string[] args) {
        int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
        using (var file = File.Create(args[0]))
        using (var writer = new BinaryWriter(file)) {
            writer.Write((short)0);
            writer.Write((short)1);
            writer.Write((short)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            foreach (int side in sizes) {
                using (var image = new Bitmap(side, side))
                using (var g = Graphics.FromImage(image))
                using (var buffer = new MemoryStream()) {
                    Brand.Draw(g, new Rectangle(0, 0, side, side));
                    image.Save(buffer, ImageFormat.Png);
                    writer.Write((byte)side);
                    writer.Write((byte)side);
                    writer.Write((short)0);
                    writer.Write((short)1);
                    writer.Write((short)32);
                    writer.Write((int)buffer.Length);
                    writer.Write(offset);
                    long pos = file.Position;
                    file.Position = offset;
                    writer.Write(buffer.ToArray());
                    offset += (int)buffer.Length;
                    file.Position = pos;
                }
            }
        }
    }
}
