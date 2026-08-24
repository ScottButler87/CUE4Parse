namespace CUE4Parse.MappingsProvider.Usmap;

public class FileUsmapTypeMappingsProvider : UsmapTypeMappingsProvider
{
    private readonly StringComparer? _stringComparer;
    private readonly string _path;
    public string FileName => Path.GetFileName(_path);

    public FileUsmapTypeMappingsProvider(string path, StringComparer? comparer = null, UsmapRecoveryOptions? recoveryOptions = null)
    {
        _stringComparer = comparer;
        _path = path;
        RecoveryOptions = recoveryOptions;
        Load(path, _stringComparer);
    }

    public override void Reload()
    {
        Load(_path, _stringComparer);
    }
}
