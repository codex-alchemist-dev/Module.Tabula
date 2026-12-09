using System.Reflection;
using Cdax.Tabula;
using Cdax.Testing.ModuleContracts;

namespace Cdax.Tabula.Tests;

/// <summary>The Cdax.Tabula.Abstractions public API contract (doc 49 section 8).</summary>
public sealed class CdaxTabulaAbstractionsApiContract : ModuleApiSurfaceContractTests
{
    protected override Assembly ModuleAssembly => typeof(ChainId).Assembly;

    protected override ModuleApiVersion ApiVersion => new(1, 0, 0);

    protected override string SnapshotPath => ModuleContractPaths.ApiSnapshot("Cdax.Tabula.Abstractions");
}
