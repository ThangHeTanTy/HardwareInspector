using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
using HardwareInspector.Core.Models.Diagnostics;
using Microsoft.Win32.SafeHandles;
using static HardwareInspector.Core.Localization.Loc;

namespace HardwareInspector.Benchmark;

/// <summary>
/// Kiểm dung lượng thật của ổ theo cách H2testw: lấp vùng trống bằng các khối 1 MiB có đánh số,
/// rồi đọc lại từng khối xem có đúng số và đúng nội dung không.
///
/// Mỗi khối mở đầu bằng 16 byte: chữ ký cố định + số thứ tự khối trên toàn bài thử, phần còn lại là
/// dãy giả ngẫu nhiên sinh từ chính số thứ tự đó. Nhờ vậy phân biệt được hai kiểu hỏng:
///  - nội dung sai hoặc toàn 0/FF: chip nhớ không tồn tại hay đã hỏng;
///  - đọc ra khối mang số khác: ổ "quay vòng" địa chỉ, ghi đè lên dữ liệu cũ — đặc trưng ổ nhái.
///
/// Ghi và đọc đều mở không qua bộ đệm của Windows (FILE_FLAG_NO_BUFFERING + WRITE_THROUGH),
/// nếu không thì đọc lại chỉ lấy từ RAM và ổ nhái vẫn "đạt". Không xoá hay sửa file có sẵn;
/// thư mục thử bị xoá khi xong hoặc khi huỷ.
/// </summary>
public static class StorageCapacityVerifier
{
    public const int BlockSize = 1 << 20;
    private const long FileSize = 1L << 30;
    private const long ReserveBytes = 64L << 20;
    private const ulong Magic = 0x5452_5550_4143_4948;   // "HICAPURT"
    private const FileOptions NoBuffering = (FileOptions)0x20000000;
    public const string FolderName = "HardwareInspector_CapacityTest";

    /// <param name="root">Gốc ổ, ví dụ "E:\".</param>
    /// <param name="maxBytes">Giới hạn dung lượng thử; null là lấp toàn bộ vùng trống.</param>
    /// <param name="progress">Phần trăm 0–100 và dòng trạng thái.</param>
    public static async Task<CapacityTestResult> RunAsync(string root, long? maxBytes,
        IProgress<(double Percent, string Text)>? progress, CancellationToken ct)
    {
        var drive = new DriveInfo(root);
        var result = new CapacityTestResult
        {
            DriveRoot = drive.RootDirectory.FullName,
            VolumeLabel = Safe(() => drive.VolumeLabel),
            VolumeSizeBytes = Safe(() => drive.TotalSize),
            IsRemovable = drive.DriveType == DriveType.Removable,
            FullTest = maxBytes is null
        };

        var folder = Path.Combine(root, FolderName);
        try
        {
            var free = drive.AvailableFreeSpace - ReserveBytes;
            var target = Math.Min(free, maxBytes ?? long.MaxValue);
            target -= target % BlockSize;
            if (target < BlockSize * 16L)
            {
                result.Error = S("Ổ gần đầy, không đủ chỗ để thử", "The drive is almost full; not enough room to test");
                return result;
            }

            Directory.CreateDirectory(folder);
            var totalBlocks = target / BlockSize;
            var fileCount = (int)((target + FileSize - 1) / FileSize);
            var seed = (ulong)Environment.TickCount64 | 1;

            await Task.Run(() => Execute(folder, totalBlocks, fileCount, seed, result, progress, ct), ct);
            result.Completed = !ct.IsCancellationRequested && result.Error is null;
        }
        catch (OperationCanceledException)
        {
            result.Error = S("Đã huỷ", "Cancelled");
        }
        catch (Exception ex)
        {
            result.Error = ex.Message;
        }
        finally
        {
            try { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); } catch { }
            result.FinishedAt = DateTime.Now;
        }
        return result;
    }

    private static unsafe void Execute(string folder, long totalBlocks, int fileCount, ulong seed,
        CapacityTestResult result, IProgress<(double, string)>? progress, CancellationToken ct)
    {
        var buffer = (byte*)NativeMemory.AlignedAlloc(BlockSize, 4096);
        try
        {
            var span = new Span<byte>(buffer, BlockSize);
            result.CacheBypassed = true;
            var blocksPerFile = FileSize / BlockSize;

            // --- Ghi ---
            var sw = Stopwatch.StartNew();
            long written = 0;
            for (var f = 0; f < fileCount && written < totalBlocks; f++)
            {
                ct.ThrowIfCancellationRequested();
                var path = Path.Combine(folder, $"{f:D5}.bin");
                using var handle = Open(path, FileMode.CreateNew, FileAccess.Write, result);
                var inFile = Math.Min(blocksPerFile, totalBlocks - written);
                for (long b = 0; b < inFile; b++)
                {
                    ct.ThrowIfCancellationRequested();
                    var index = written;
                    Fill(span, index, seed);
                    try
                    {
                        RandomAccess.Write(handle, span, b * BlockSize);
                    }
                    catch (IOException ex) when (IsDiskFull(ex))
                    {
                        // Ổ khai dư dung lượng đôi khi báo đầy sớm — vẫn kiểm phần đã ghi.
                        totalBlocks = written;
                        break;
                    }
                    written++;
                    result.TestedBytes = written * BlockSize;
                    if ((written & 31) == 0)
                    {
                        var mbps = written / Math.Max(0.001, sw.Elapsed.TotalSeconds);
                        result.WriteMBps = mbps * BlockSize / 1e6;
                        progress?.Report((written * 50d / totalBlocks,
                            S($"Đang ghi {written / 1024d:0.0} / {totalBlocks / 1024d:0.0} GB — {result.WriteMBps:0} MB/s",
                              $"Writing {written / 1024d:0.0} / {totalBlocks / 1024d:0.0} GB — {result.WriteMBps:0} MB/s")));
                    }
                }
                handle.Dispose();
            }
            result.WriteMBps = written * (double)BlockSize / 1e6 / Math.Max(0.001, sw.Elapsed.TotalSeconds);

            // --- Đọc lại ---
            sw.Restart();
            long read = 0;
            for (var f = 0; f < fileCount && read < written; f++)
            {
                ct.ThrowIfCancellationRequested();
                var path = Path.Combine(folder, $"{f:D5}.bin");
                if (!File.Exists(path)) break;
                using var handle = Open(path, FileMode.Open, FileAccess.Read, result);
                var inFile = Math.Min(blocksPerFile, written - read);
                for (long b = 0; b < inFile; b++)
                {
                    ct.ThrowIfCancellationRequested();
                    var index = read;
                    int got;
                    try { got = RandomAccess.Read(handle, span, b * BlockSize); }
                    catch (IOException) { got = 0; }

                    var status = got == BlockSize ? Verify(span, index, seed) : BlockStatus.Bad;
                    if (status != BlockStatus.Good)
                    {
                        if (status == BlockStatus.Aliased) result.AliasedBytes += BlockSize;
                        else result.BadBytes += BlockSize;
                        result.FirstBadOffsetBytes ??= index * BlockSize;
                    }

                    read++;
                    if ((read & 31) == 0)
                    {
                        result.ReadMBps = read * (double)BlockSize / 1e6 / Math.Max(0.001, sw.Elapsed.TotalSeconds);
                        var bad = (result.BadBytes + result.AliasedBytes) / 1048576;
                        progress?.Report((50 + read * 50d / written,
                            S($"Đang đọc lại {read / 1024d:0.0} / {written / 1024d:0.0} GB — {result.ReadMBps:0} MB/s{(bad > 0 ? $" — {bad} MB SAI" : string.Empty)}",
                              $"Verifying {read / 1024d:0.0} / {written / 1024d:0.0} GB — {result.ReadMBps:0} MB/s{(bad > 0 ? $" — {bad} MB WRONG" : string.Empty)}")));
                    }
                }
            }
            result.ReadMBps = read * (double)BlockSize / 1e6 / Math.Max(0.001, sw.Elapsed.TotalSeconds);
            result.TestedBytes = written * BlockSize;
            progress?.Report((100, result.Summary));
        }
        finally
        {
            NativeMemory.AlignedFree(buffer);
        }
    }

    private static SafeFileHandle Open(string path, FileMode mode, FileAccess access, CapacityTestResult result)
    {
        var share = FileShare.None;
        try
        {
            return File.OpenHandle(path, mode, access, share, FileOptions.WriteThrough | NoBuffering);
        }
        catch (Exception) when (mode == FileMode.Open || !File.Exists(path))
        {
            // Hệ thống tệp không cho mở không đệm: vẫn thử, nhưng đánh dấu kết quả kém tin cậy hơn.
            result.CacheBypassed = false;
            return File.OpenHandle(path, mode, access, share, FileOptions.WriteThrough);
        }
    }

    private enum BlockStatus { Good, Bad, Aliased }

    internal static void Fill(Span<byte> block, long index, ulong seed)
    {
        BinaryPrimitives.WriteUInt64LittleEndian(block, Magic);
        BinaryPrimitives.WriteInt64LittleEndian(block[8..], index);
        var x = Mix(seed, index);
        var words = MemoryMarshal.Cast<byte, ulong>(block[16..]);
        for (var i = 0; i < words.Length; i++)
        {
            x ^= x << 13; x ^= x >> 7; x ^= x << 17;
            words[i] = x;
        }
    }

    private static BlockStatus Verify(ReadOnlySpan<byte> block, long index, ulong seed)
    {
        if (BinaryPrimitives.ReadUInt64LittleEndian(block) != Magic) return BlockStatus.Bad;
        var stored = BinaryPrimitives.ReadInt64LittleEndian(block[8..]);
        if (stored != index) return BlockStatus.Aliased;
        var x = Mix(seed, index);
        var words = MemoryMarshal.Cast<byte, ulong>(block[16..]);
        for (var i = 0; i < words.Length; i++)
        {
            x ^= x << 13; x ^= x >> 7; x ^= x << 17;
            if (words[i] != x) return BlockStatus.Bad;
        }
        return BlockStatus.Good;
    }

    internal static bool CheckBlock(ReadOnlySpan<byte> block, long index, ulong seed) => Verify(block, index, seed) == BlockStatus.Good;

    private static ulong Mix(ulong seed, long index)
    {
        var z = seed + (ulong)index * 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        z ^= z >> 31;
        return z == 0 ? 1 : z;
    }

    private static bool IsDiskFull(IOException ex) => (ex.HResult & 0xFFFF) is 112 or 39;   // ERROR_DISK_FULL, ERROR_HANDLE_DISK_FULL

    private static T? Safe<T>(Func<T> f)
    {
        try { return f(); } catch { return default; }
    }
}
