using Shoebox.Core.Model;

namespace Shoebox.Core.Metadata;

public interface IMetadataReader
{
    MediaMetadata Read(string path);
}
