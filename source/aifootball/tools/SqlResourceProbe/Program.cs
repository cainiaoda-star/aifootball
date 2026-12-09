var asm = System.Runtime.Loader.AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[0]));
foreach (var name in asm.GetManifestResourceNames().Where(n => n.StartsWith("Sql.", StringComparison.Ordinal)).OrderBy(n => n, StringComparer.Ordinal))
    Console.WriteLine(name);
