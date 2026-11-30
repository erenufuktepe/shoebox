using Shoebox.Core.Grouping;

namespace Shoebox.Core.Tests.Grouping;

public class PairKeysTests
{
    [Fact]
    public void LivePhotoHalves_ShareKey()
    {
        var photo = PairKeys.For("IMG_1234.HEIC");

        Assert.Equal(photo, PairKeys.For("IMG_1234.MOV"));
        Assert.Equal(photo, PairKeys.For("IMG_E1234.HEIC"));
    }

    [Fact]
    public void EditedCopyPrefix_IsCaseInsensitive()
    {
        Assert.Equal(PairKeys.For("IMG_1234.MOV"), PairKeys.For("img_e1234.heic"));
    }

    [Fact]
    public void CopySuffix_DiffersFromOriginal()
    {
        Assert.NotEqual(PairKeys.For("IMG_1234.HEIC"), PairKeys.For("IMG_1234(1).HEIC"));
    }

    [Fact]
    public void SameNameInOtherDirectory_DiffersFromOriginal()
    {
        Assert.NotEqual(PairKeys.For(@"2026\06\IMG_1234.HEIC"), PairKeys.For(@"2026\07\IMG_1234.HEIC"));
    }

    [Fact]
    public void DirectoryComparison_IsCaseInsensitive()
    {
        Assert.Equal(PairKeys.For(@"DCIM\100APPLE\IMG_1234.HEIC"), PairKeys.For(@"dcim\100apple\IMG_1234.MOV"));
    }
}
