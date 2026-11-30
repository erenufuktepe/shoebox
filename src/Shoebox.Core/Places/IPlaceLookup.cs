using Shoebox.Core.Model;

namespace Shoebox.Core.Places;

public interface IPlaceLookup
{
    Place? Find(GeoPoint p);
}
