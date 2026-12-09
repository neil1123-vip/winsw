using System;
using System.Buffers.Binary;
using System.IO;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using WinSW.Util;

namespace WinSW.Native
{
    internal static class Resources
    {
        private const int VersionResourceType = 16;
        private const int VersionResourceId = 1;
        private const int ResourceDirectoryFlag = int.MinValue;

        internal static void UpdateCompanyName(string path, string outputPath, string companyName)
        {
            using var source = File.OpenRead(path);
            outputPath = Path.GetFullPath(outputPath);
            string temporaryPath = Path.Combine(Path.GetDirectoryName(outputPath)!, Path.GetRandomFileName());
            new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write).Dispose();
            try
            {
                // 使用 Windows 文件复制保留下载来源标记等附加数据流。
                File.Copy(path, temporaryPath, overwrite: true);
                var temporary = new FileInfo(temporaryPath);
                bool readOnly = temporary.IsReadOnly;
                if (readOnly)
                {
                    temporary.IsReadOnly = false;
                }

                using (var output = File.Open(temporaryPath, FileMode.Open, FileAccess.ReadWrite))
                {
                    PatchVersionResources(output, companyName);
                }

                if (readOnly)
                {
                    temporary.IsReadOnly = true;
                }

                FileHelper.MoveOrReplaceFile(temporaryPath, outputPath);
            }
            catch (Exception error)
            {
                try
                {
                    var temporary = new FileInfo(temporaryPath);
                    if (temporary.Exists && temporary.IsReadOnly)
                    {
                        temporary.IsReadOnly = false;
                    }

                    temporary.Delete();
                }
                catch (Exception cleanupError) when (cleanupError is IOException or UnauthorizedAccessException)
                {
                    throw new CommandException($"{error.Message} Could not remove the temporary executable '{temporaryPath}'. {cleanupError.Message}", error);
                }

                throw;
            }
        }

        private static void PatchVersionResources(FileStream file, string companyName)
        {
            // 单文件包保存绝对文件偏移，重建 PE 资源会破坏包布局。
            file.Position = 0;
            using var pe = new PEReader(file, PEStreamOptions.LeaveOpen);
            var headers = pe.PEHeaders;
            var directory = headers.PEHeader?.ResourceTableDirectory ?? throw InvalidVersionResource();
            ReadOnlySpan<byte> resources = ReadResource(file, headers, directory.RelativeVirtualAddress, directory.Size);
            int typeDirectory = FindResourceDirectory(resources, 0, VersionResourceType);
            int nameDirectory = FindResourceDirectory(resources, typeDirectory, VersionResourceId);
            var languages = DirectoryEntries(resources, nameDirectory);
            if (languages.IsEmpty)
            {
                throw InvalidVersionResource();
            }

            for (int entry = 0; entry < languages.Length; entry += 8)
            {
                int dataOffset = BinaryPrimitives.ReadInt32LittleEndian(languages[(entry + 4)..]);
                if (dataOffset < 0 || dataOffset > resources.Length - 16)
                {
                    throw InvalidVersionResource();
                }

                int rva = BinaryPrimitives.ReadInt32LittleEndian(resources[dataOffset..]);
                int size = BinaryPrimitives.ReadInt32LittleEndian(resources[(dataOffset + 4)..]);
                byte[] version = ReadResource(file, headers, rva, size);
                PatchCompanyName(version, companyName);
                file.Position -= version.Length;
                file.Write(version);
            }
        }

        private static byte[] ReadResource(FileStream file, PEHeaders headers, int rva, int size)
        {
            int sectionIndex = headers.GetContainingSectionIndex(rva);
            if (sectionIndex < 0 || size <= 0)
            {
                throw InvalidVersionResource();
            }

            var section = headers.SectionHeaders[sectionIndex];
            long sectionOffset = (long)rva - section.VirtualAddress;
            long fileOffset = section.PointerToRawData + sectionOffset;
            if (sectionOffset < 0 || sectionOffset + size > section.SizeOfRawData ||
                fileOffset < 0 || fileOffset + size > file.Length)
            {
                throw InvalidVersionResource();
            }

            var data = new byte[size];
            file.Position = fileOffset;
            file.ReadExactly(data);
            return data;
        }

        private static ReadOnlySpan<byte> DirectoryEntries(ReadOnlySpan<byte> resources, int offset)
        {
            if (offset < 0 || offset > resources.Length - 16)
            {
                throw InvalidVersionResource();
            }

            int count = BinaryPrimitives.ReadUInt16LittleEndian(resources[(offset + 12)..]) +
                BinaryPrimitives.ReadUInt16LittleEndian(resources[(offset + 14)..]);
            if (count * 8 > resources.Length - offset - 16)
            {
                throw InvalidVersionResource();
            }

            return resources.Slice(offset + 16, count * 8);
        }

        private static int FindResourceDirectory(ReadOnlySpan<byte> resources, int offset, int id)
        {
            var entries = DirectoryEntries(resources, offset);
            for (int entry = 0; entry < entries.Length; entry += 8)
            {
                int target = BinaryPrimitives.ReadInt32LittleEndian(entries[(entry + 4)..]);
                if (BinaryPrimitives.ReadInt32LittleEndian(entries[entry..]) == id && target < 0)
                {
                    return target & ~ResourceDirectoryFlag;
                }
            }

            throw InvalidVersionResource();
        }

        private static void PatchCompanyName(Span<byte> version, string companyName)
        {
            var root = TakeVersionBlock(ref version, out var key, out int valueOffset, out int valueLength);
            int childrenOffset = Align4(valueOffset + valueLength);
            if (!key.SequenceEqual("VS_VERSION_INFO") || childrenOffset > root.Length)
            {
                throw InvalidVersionResource();
            }

            var children = root[childrenOffset..];
            bool updated = false;
            while (!children.IsEmpty)
            {
                var info = TakeVersionBlock(ref children, out var infoKey, out valueOffset, out _);
                if (!infoKey.SequenceEqual("StringFileInfo"))
                {
                    continue;
                }

                var tables = info[valueOffset..];
                while (!tables.IsEmpty)
                {
                    var table = TakeVersionBlock(ref tables, out _, out valueOffset, out _);
                    var strings = table[valueOffset..];
                    while (!strings.IsEmpty)
                    {
                        var entry = TakeVersionBlock(ref strings, out var entryKey, out valueOffset, out valueLength);
                        if (!entryKey.SequenceEqual("CompanyName"))
                        {
                            continue;
                        }

                        // 容量由块边界决定，较短的名称也能再次改长。
                        var value = MemoryMarshal.Cast<byte, char>(entry[valueOffset..]);
                        int newLength = companyName.Length + 1;
                        if (BinaryPrimitives.ReadUInt16LittleEndian(entry[4..]) != 1 ||
                            valueLength == 0 || valueLength > value.Length || value[valueLength - 1] != '\0' ||
                            newLength > value.Length || companyName.Contains('\0'))
                        {
                            throw InvalidVersionResource();
                        }

                        BinaryPrimitives.WriteUInt16LittleEndian(entry[2..], (ushort)newLength);
                        companyName.AsSpan().CopyTo(value);
                        value[companyName.Length..].Clear();
                        updated = true;
                    }
                }
            }

            if (!updated)
            {
                throw InvalidVersionResource();
            }
        }

        private static Span<byte> TakeVersionBlock(ref Span<byte> remaining, out ReadOnlySpan<char> key, out int valueOffset, out int valueLength)
        {
            const int HeaderSize = 6;
            if (remaining.Length < HeaderSize)
            {
                throw InvalidVersionResource();
            }

            int length = BinaryPrimitives.ReadUInt16LittleEndian(remaining);
            if (length < HeaderSize || length > remaining.Length)
            {
                throw InvalidVersionResource();
            }

            var block = remaining[..length];
            remaining = remaining[Math.Min(Align4(length), remaining.Length)..];
            var text = MemoryMarshal.Cast<byte, char>(block[HeaderSize..]);
            int keyLength = text.IndexOf('\0');
            if (keyLength < 0)
            {
                throw InvalidVersionResource();
            }

            key = text[..keyLength];
            int keySize = (keyLength + 1) * sizeof(char);
            valueOffset = Math.Min(Align4(HeaderSize + keySize), length);
            valueLength = BinaryPrimitives.ReadUInt16LittleEndian(block[2..]);
            return block;
        }

        private static int Align4(int length) => (length + 3) & ~3;

        private static CommandException InvalidVersionResource() => new("Could not update CompanyName in the executable version resource.");
    }
}
