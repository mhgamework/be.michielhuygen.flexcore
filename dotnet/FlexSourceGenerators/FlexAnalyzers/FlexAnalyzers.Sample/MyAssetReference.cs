namespace MyNamespace;

public class MyAssetReference
{
    public static implicit operator MyAssetReference(string path) => new MyAssetReference();
}