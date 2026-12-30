using System.Reflection;
using System.Runtime.Loader;

namespace Stream;

/// <summary>
/// Assembly plumbing for AutoCAD / Civil 3D 2025-2027 (.NET 10).
/// Embeds runtime NuGet dependencies (CommunityToolkit.Mvvm) inside Stream.dll so the add-in
/// still loads reliably even if only the single DLL is copied or NETLOADed from a temp folder.
/// </summary>
internal static class AssemblyBootstrap
{
    private const string EmbeddedPrefix = "Stream.deps.";

    private static readonly string[] OwnedAssets =
    [
        "Stream.Core",
        "Stream.UI",
        "CommunityToolkit.Mvvm",
    ];

    private static readonly List<AssemblyLoadContext> s_hooked = [];
    private static AssemblyDependencyResolver? s_resolver;
    private static AssemblyLoadContext? s_pluginContext;
    private static bool s_installed;
    private static bool s_preloaded;

    public static void Install()
    {
        if (s_installed)
            return;

        s_installed = true;
        s_resolver = TryCreateDependencyResolver();
        s_pluginContext = AssemblyLoadContext.GetLoadContext(typeof(AppEntry).Assembly);

        foreach (AssemblyLoadContext context in AssemblyLoadContext.All)
            Hook(context);

        if (s_pluginContext != null)
            Hook(s_pluginContext);

        Hook(AssemblyLoadContext.Default);
        AppDomain.CurrentDomain.AssemblyResolve += OnAssemblyResolve;

        PreloadOwnedStack();
    }

    public static void Uninstall()
    {
        if (!s_installed)
            return;

        foreach (AssemblyLoadContext context in s_hooked)
        {
            try { context.Resolving -= OnResolving; }
            catch { /* context may already be unloaded */ }
        }

        s_hooked.Clear();
        AppDomain.CurrentDomain.AssemblyResolve -= OnAssemblyResolve;
        s_installed = false;
        s_preloaded = false;
    }

    private static void Hook(AssemblyLoadContext context)
    {
        if (s_hooked.Contains(context))
            return;

        s_hooked.Add(context);
        context.Resolving += OnResolving;
    }

    private static void PreloadOwnedStack()
    {
        if (s_preloaded)
            return;

        s_preloaded = true;
        AssemblyLoadContext context = s_pluginContext ?? AssemblyLoadContext.Default;

        foreach (string simpleName in OwnedAssets)
        {
            try
            {
                if (IsLoadedIn(context, simpleName))
                    continue;

                string? path = ResolvePath(simpleName);
                if (path != null)
                {
                    context.LoadFromAssemblyPath(path);
                    continue;
                }

                LoadEmbedded(context, simpleName);
            }
            catch
            {
                // Ignore preload failures; real errors surface when the type is resolved.
            }
        }
    }

    private static Assembly? OnResolving(AssemblyLoadContext context, AssemblyName name)
    {
        if (!ReferenceEquals(context, s_pluginContext))
            return null;

        string? simpleName = name.Name;
        if (string.IsNullOrEmpty(simpleName) ||
            !OwnedAssets.Contains(simpleName, StringComparer.OrdinalIgnoreCase))
            return null;

        try
        {
            string? path = ResolvePath(simpleName);
            if (path != null)
                return context.LoadFromAssemblyPath(path);

            return LoadEmbedded(context, simpleName);
        }
        catch
        {
            return null;
        }
    }

    private static Assembly? OnAssemblyResolve(object? sender, ResolveEventArgs args)
    {
        string simpleName;
        try
        {
            simpleName = new AssemblyName(args.Name).Name ?? string.Empty;
        }
        catch
        {
            return null;
        }

        if (!OwnedAssets.Contains(simpleName, StringComparer.OrdinalIgnoreCase))
            return null;

        AssemblyLoadContext context = s_pluginContext ?? AssemblyLoadContext.Default;
        try
        {
            string? path = ResolvePath(simpleName);
            if (path != null)
                return context.LoadFromAssemblyPath(path);

            return LoadEmbedded(context, simpleName);
        }
        catch
        {
            return null;
        }
    }

    private static string? ResolvePath(string simpleName)
    {
        try
        {
            string? path = s_resolver?.ResolveAssemblyToPath(new AssemblyName(simpleName));
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
                return path;
        }
        catch
        {
            // Fall back to assembly directory probing.
        }

        string location = typeof(AppEntry).Assembly.Location;
        string? folder = string.IsNullOrEmpty(location) ? null : Path.GetDirectoryName(location);
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
            return null;

        string candidate = Path.Combine(folder, simpleName + ".dll");
        return File.Exists(candidate) ? candidate : null;
    }

    private static Assembly? LoadEmbedded(AssemblyLoadContext context, string simpleName)
    {
        Assembly self = typeof(AppEntry).Assembly;
        string? resourceName = self.GetManifestResourceNames()
            .FirstOrDefault(name =>
                name.StartsWith(EmbeddedPrefix, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(ExtractSimpleName(name), simpleName, StringComparison.OrdinalIgnoreCase));

        if (resourceName == null)
            return null;

        using System.IO.Stream? stream = self.GetManifestResourceStream(resourceName);
        if (stream == null)
            return null;

        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        buffer.Position = 0;
        return context.LoadFromStream(buffer);
    }

    private static string ExtractSimpleName(string resourceName)
    {
        string name = resourceName[EmbeddedPrefix.Length..];
        return name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
            ? name[..^4]
            : name;
    }

    private static bool IsLoadedIn(AssemblyLoadContext context, string simpleName)
        => context.Assemblies.Any(a =>
            string.Equals(a.GetName().Name, simpleName, StringComparison.OrdinalIgnoreCase));

    private static AssemblyDependencyResolver? TryCreateDependencyResolver()
    {
        try
        {
            string location = typeof(AppEntry).Assembly.Location;
            return string.IsNullOrEmpty(location) ? null : new AssemblyDependencyResolver(location);
        }
        catch
        {
            return null;
        }
    }
}
