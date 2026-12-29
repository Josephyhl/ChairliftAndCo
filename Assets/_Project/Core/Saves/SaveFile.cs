using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace ChairliftCo.Core.Saves
{
    /// <summary>
    /// One saved game as a file (M12.2), the same for the game's own saves and for the .chairlift files that go to other computers. In this order, all
    /// numbers little-endian:
    /// <code>
    /// 8   "CHAIRLFT"
    /// 4   version of the file's order (1)
    /// 4   version of the save's contents (SaveSchema.Current when written)
    /// 4   length of the summary, 4 of the picture, 8 of the compressed game, 8 of the game uncompressed
    /// 32  SHA-256 of everything above and the summary
    /// 32  SHA-256 of the picture and the compressed game
    ///     the summary, the picture, the game (Deflate); summary and game as StateFormat writes them
    /// </code>
    /// A list of saves reads the beginning only. Nothing is believed before its checksum is right, and no length before it is in bounds.
    /// </summary>
    public static class SaveFile
    {
        public const int FileVersion = 1;
        public const int LongestSummary = 64 * 1024, LongestPicture = 1024 * 1024;
        public const long LongestGame = 512L * 1024 * 1024;
        const int HashLength = 32, HeadLength = 8 + 4 + 4 + 4 + 4 + 8 + 8, FrontLength = HeadLength + 2 * HashLength;
        static readonly byte[] Magic = Encoding.ASCII.GetBytes("CHAIRLFT");

        /// <summary>What is before the game in a file.</summary>
        public sealed class Front
        {
            public SaveSummary Summary;
            public byte[] Picture;
            public int SchemaVersion;
            internal int PictureLength;
            internal long PackedLength, GameLength;
            internal byte[] BodyHash;
        }

        /// <summary>Everything of a game: what <see cref="Write"/> puts into a file. The state is compressed here, so this belongs on a worker thread.</summary>
        public static void Write(Stream to, SaveSummary summary, byte[] picture, byte[] game, int schemaVersion)
        {
            if (picture != null && picture.Length > LongestPicture) picture = null; // a game is worth more than its picture
            if (game.LongLength > LongestGame) throw new InvalidOperationException("The game is too large to be saved.");
            byte[] packed = Pack(game);
            Write(to, summary, picture, packed, game.LongLength, schemaVersion);
        }

        static void Write(Stream to, SaveSummary summary, byte[] picture, byte[] packed, long gameLength, int schemaVersion)
        {
            summary.SchemaVersion = schemaVersion;
            summary.HasPicture = picture != null && picture.Length > 0;
            picture ??= Array.Empty<byte>();
            byte[] about = StateFormat.Write(summary);
            if (about.Length > LongestSummary) throw new InvalidOperationException("The summary of a save is too long.");
            var head = new MemoryStream();
            var writer = new BinaryWriter(head);
            writer.Write(Magic);
            writer.Write(FileVersion);
            writer.Write(schemaVersion);
            writer.Write(about.Length);
            writer.Write(picture.Length);
            writer.Write(packed.LongLength);
            writer.Write(gameLength);
            byte[] first = head.ToArray();
            to.Write(first, 0, first.Length);
            to.Write(Hash(first, about), 0, HashLength);
            to.Write(Hash(picture, packed), 0, HashLength);
            to.Write(about, 0, about.Length);
            to.Write(picture, 0, picture.Length);
            to.Write(packed, 0, packed.Length);
        }

        /// <summary>Copies a file with another summary, for a new name; the game in it stays as it is.</summary>
        public static void Rewrite(Stream from, Stream to, Func<SaveSummary, SaveSummary> change)
        {
            var front = ReadFront(from, picture: true);
            byte[] packed = ReadPacked(from, front);
            Write(to, change(front.Summary), front.Picture, packed, front.GameLength, front.SchemaVersion);
        }

        /// <summary>Reads the beginning and leaves the stream at the game. Needs a stream that can seek.</summary>
        /// <param name="picture">Reads the picture too; otherwise passes over it.</param>
        public static Front ReadFront(Stream from, bool picture)
        {
            byte[] first = Take(from, HeadLength);
            if (!first.AsSpan(0, Magic.Length).SequenceEqual(Magic)) throw new SaveFormatException("This is no saved game.");
            var reader = new BinaryReader(new MemoryStream(first, Magic.Length, HeadLength - Magic.Length));
            int version = reader.ReadInt32();
            var front = new Front { SchemaVersion = reader.ReadInt32() };
            if (version > FileVersion) throw new NewerSaveException(front.SchemaVersion);
            int about = reader.ReadInt32();
            front.PictureLength = reader.ReadInt32();
            front.PackedLength = reader.ReadInt64();
            front.GameLength = reader.ReadInt64();
            if (version < 1 || front.SchemaVersion < 1 || about < 1 || about > LongestSummary || front.PictureLength < 0 || front.PictureLength > LongestPicture
                || front.PackedLength < 1 || front.GameLength < 1 || front.GameLength > LongestGame || front.PackedLength > front.GameLength + front.GameLength / 100 + 1024)
                throw new SaveFormatException("The beginning of the file makes no sense.");
            byte[] hash = Take(from, HashLength);
            front.BodyHash = Take(from, HashLength);
            if (from.Length != FrontLength + about + front.PictureLength + front.PackedLength) throw new SaveFormatException("The file is not as long as it should be.");
            byte[] summary = Take(from, about);
            if (!hash.AsSpan().SequenceEqual(Hash(first, summary))) throw new SaveFormatException("The beginning of the file is damaged.");
            front.Summary = StateFormat.Read<SaveSummary>(summary);
            front.Summary.SchemaVersion = front.SchemaVersion;
            front.Summary.HasPicture = front.PictureLength > 0;
            front.Summary.SizeBytes = from.Length;
            if (picture) front.Picture = Take(from, front.PictureLength);
            else from.Seek(front.PictureLength, SeekOrigin.Current);
            return front;
        }

        /// <summary>The game behind a front that was read with its picture, unpacked and checked.</summary>
        public static byte[] ReadGame(Stream from, Front front)
        {
            byte[] packed = ReadPacked(from, front);
            var game = new MemoryStream((int)Math.Min(front.GameLength, 32L * packed.Length + 1024));
            using (var deflate = new DeflateStream(new MemoryStream(packed), CompressionMode.Decompress))
            {
                var buffer = new byte[81920];
                try
                {
                    for (int n; (n = deflate.Read(buffer, 0, buffer.Length)) > 0;)
                    {
                        if (game.Length + n > front.GameLength) throw new SaveFormatException("There is more in the file than it says.");
                        game.Write(buffer, 0, n);
                    }
                }
                catch (InvalidDataException)
                {
                    throw new SaveFormatException("The game in the file cannot be unpacked.");
                }
            }

            if (game.Length != front.GameLength) throw new SaveFormatException("There is less in the file than it says.");
            return game.ToArray();
        }

        /// <summary>Reads a whole file only to see that nothing in it is damaged.</summary>
        public static Front Check(Stream from)
        {
            var front = ReadFront(from, picture: true);
            ReadPacked(from, front);
            return front;
        }

        const int WidestPicture = 2_048;

        /// <summary>Whether a picture is a PNG or JPEG of a size for a save: a small file can unpack to one that fills the memory.</summary>
        public static bool CanBeShown(byte[] picture)
        {
            var (width, height) = SizeOf(picture);
            return width > 0 && height > 0 && width <= WidestPicture && height <= WidestPicture;
        }

        /// <summary>What a PNG or JPEG says of its size; nothing when it is neither.</summary>
        static (int Width, int Height) SizeOf(byte[] p)
        {
            int Short(int at) => p[at] << 8 | p[at + 1];
            if (p.Length > 24 && p[0] == 0x89 && p[1] == 'P' && p[2] == 'N' && p[3] == 'G') return (Short(16) << 16 | Short(18), Short(20) << 16 | Short(22));
            if (p.Length < 4 || p[0] != 0xFF || p[1] != 0xD8) return default;
            for (int at = 2; at + 9 < p.Length && p[at] == 0xFF; at += 2 + Short(at + 2))
                if (p[at + 1] >= 0xC0 && p[at + 1] <= 0xCF && p[at + 1] != 0xC4 && p[at + 1] != 0xC8 && p[at + 1] != 0xCC) return (Short(at + 7), Short(at + 5));
            return default;
        }

        static byte[] ReadPacked(Stream from, Front front)
        {
            if (front.Picture == null) throw new InvalidOperationException("The checksum needs the picture too.");
            byte[] packed = Take(from, checked((int)front.PackedLength));
            if (!front.BodyHash.AsSpan().SequenceEqual(Hash(front.Picture, packed))) throw new SaveFormatException("The game in the file is damaged.");
            return packed;
        }

        static byte[] Pack(byte[] game)
        {
            var packed = new MemoryStream();
            using (var deflate = new DeflateStream(packed, CompressionLevel.Fastest, leaveOpen: true)) deflate.Write(game, 0, game.Length);
            return packed.ToArray();
        }

        static byte[] Take(Stream from, int length)
        {
            if (length > from.Length - from.Position) throw new SaveFormatException("The file ends too early.");
            var bytes = new byte[length];
            for (int at = 0; at < length;)
            {
                int n = from.Read(bytes, at, length - at);
                if (n <= 0) throw new SaveFormatException("The file ends too early.");
                at += n;
            }

            return bytes;
        }

        static byte[] Hash(byte[] a, byte[] b)
        {
            using var sha = SHA256.Create();
            sha.TransformBlock(a, 0, a.Length, null, 0);
            sha.TransformFinalBlock(b, 0, b.Length);
            return sha.Hash;
        }
    }

    /// <summary>The save was made by a later version of the game.</summary>
    public sealed class NewerSaveException : Exception
    {
        public NewerSaveException(int schemaVersion) : base("The save comes from a later version of the game.") => SchemaVersion = schemaVersion;
        public int SchemaVersion { get; }
    }
}
