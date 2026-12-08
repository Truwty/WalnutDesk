using WalnutDesk.Core.Imaging;
using WalnutDesk.Rendering.Icons;

namespace WalnutDesk.Integration.Tests;

/// <summary>The program's own icon, painted from code: every size, what it looks like at a glance, and that the .ico file in the repository is exactly what the code paints.</summary>
public class DeskIconTests
{
    public static readonly int[] AllSizes = DeskIcon.Sizes.ToArray();

    private static string? RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Branding.props")) && Directory.Exists(Path.Combine(dir.FullName, "assets"))) return dir.FullName;
        return null;
    }

    [Fact]
    public void The_sizes_are_the_ones_Windows_asks_for_in_the_title_bar_taskbar_tray_and_explorer()
    {
        foreach (var needed in new[] { 16, 20, 24, 32, 40, 48, 64, 256 })
            Assert.Contains(needed, AllSizes);
        Assert.Equal(AllSizes.OrderBy(s => s).ToArray(), AllSizes);
        Assert.Equal(AllSizes.Distinct().Count(), AllSizes.Length);
    }

    [Fact]
    public void Every_size_is_painted_at_exactly_that_size()
    {
        foreach (var size in AllSizes)
        {
            var picture = DeskIcon.Paint(size);
            Assert.Equal(size, picture.Width);
            Assert.Equal(size, picture.Height);
        }
    }

    [Fact]
    public void The_tile_is_rounded_so_the_corners_are_clear_and_the_middle_is_solid()
    {
        foreach (var size in AllSizes)
        {
            var p = DeskIcon.Paint(size);
            Assert.Equal(0, (int)(p[size - 1, size - 1] >> 24));
            Assert.Equal(0, (int)(p[size - 1, 0] >> 24));
            Assert.Equal(255, (int)(p[size / 2, size / 2] >> 24));
        }
    }

    [Fact]
    public void The_big_icon_is_a_real_picture_not_a_flat_square()
    {
        var p = DeskIcon.Paint(256);
        var colours = new HashSet<uint>();
        for (var y = 0; y < 256; y += 3)
            for (var x = 0; x < 256; x += 3)
                colours.Add(p[x, y]);
        Assert.True(colours.Count > 200, $"only {colours.Count} different colours");
    }

    [Fact]
    public void Painting_twice_gives_the_same_picture_so_the_file_in_the_repository_can_be_checked_against_the_code()
    {
        foreach (var size in new[] { 16, 48, 256 })
        {
            var a = DeskIcon.Paint(size);
            var b = DeskIcon.Paint(size);
            for (var y = 0; y < size; y++)
                for (var x = 0; x < size; x++)
                    if (a[x, y] != b[x, y]) throw new Exception($"the {size} px icon differs at {x},{y}");
        }
    }

    [Fact]
    public void The_icon_file_holds_every_size_in_a_valid_directory()
    {
        var file = DeskIcon.IcoFile();
        Assert.True(file.Length > 1000, "a real file");
        Assert.Equal(0, BitConverter.ToUInt16(file, 0));                     // reserved
        Assert.Equal(1, BitConverter.ToUInt16(file, 2));                     // 1 = icon
        var count = BitConverter.ToUInt16(file, 4);
        Assert.Equal(AllSizes.Length, count);
        for (var i = 0; i < count; i++)
        {
            var entry = 6 + i * 16;
            var width = file[entry] == 0 ? 256 : file[entry];
            Assert.Equal(AllSizes[i], width);
            var length = BitConverter.ToInt32(file, entry + 8);
            var offset = BitConverter.ToInt32(file, entry + 12);
            Assert.True(length > 0 && offset >= 6 + count * 16 && offset + length <= file.Length, $"image {i} lies inside the file");
        }
    }

    [Fact]
    public void The_icon_file_in_the_repository_is_exactly_what_the_code_paints()
    {
        var root = RepositoryRoot();
        Assert.NotNull(root);
        var path = Path.Combine(root!, "assets", "icons", "WalnutDesk.ico");
        Assert.True(File.Exists(path), "assets/icons/WalnutDesk.ico exists (make it with: WalnutDesk.Preview icon <file>)");
        Assert.True(File.ReadAllBytes(path).AsSpan().SequenceEqual(DeskIcon.IcoFile()), "the committed icon is out of date: paint it again with the preview tool");
    }
}
