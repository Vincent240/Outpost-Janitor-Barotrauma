using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
// Lists an assembly's identity, its assembly references, and which referenced assembly each external type comes from.
foreach (var path in args)
{
    using var fs = File.OpenRead(path);
    using var pe = new PEReader(fs);
    var md = pe.GetMetadataReader();
    var def = md.GetAssemblyDefinition();
    Console.WriteLine($"== {Path.GetFileName(path)}: {md.GetString(def.Name)} {def.Version}");
    foreach (var h in md.AssemblyReferences)
    {
        var r = md.GetAssemblyReference(h);
        Console.WriteLine($"   ref {md.GetString(r.Name)} {r.Version}");
    }
    var byAsm = new Dictionary<string, List<string>>();
    foreach (var th in md.TypeReferences)
    {
        var t = md.GetTypeReference(th);
        string scope = t.ResolutionScope.Kind == HandleKind.AssemblyReference
            ? md.GetString(md.GetAssemblyReference((AssemblyReferenceHandle)t.ResolutionScope).Name) : t.ResolutionScope.Kind.ToString();
        if (!byAsm.TryGetValue(scope, out var list)) byAsm[scope] = list = new();
        list.Add(md.GetString(t.Namespace) + "." + md.GetString(t.Name));
    }
    foreach (var (asm, types) in byAsm.Where(k => !k.Key.StartsWith("System") && k.Key != "netstandard"))
        Console.WriteLine($"   types from {asm}: {string.Join(", ", types.Distinct().OrderBy(x => x).Take(12))}{(types.Count > 12 ? ", ..." : "")}");
}
