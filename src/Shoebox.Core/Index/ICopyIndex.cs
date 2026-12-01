namespace Shoebox.Core.Index;

internal interface ICopyIndex
{
    bool TryAddFile(IndexedFile file);

    IndexedFile? FindByHash(string hash);

    void Remove(string relativePath);
}
