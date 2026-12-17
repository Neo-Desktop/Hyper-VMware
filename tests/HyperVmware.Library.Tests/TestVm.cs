using HyperVmware.Library;

namespace HyperVmware.Library.Tests;

/// <summary>
/// A virtual machine for the tests.
/// </summary>
/// <param name="Id">The GUID.</param>
/// <param name="Name">The display name.</param>
/// <param name="Notes">The notes.</param>
/// <param name="StateKind">The power state group.</param>
internal sealed record TestVm(string Id, string Name, string Notes = "", LibraryStateKind StateKind = LibraryStateKind.Off) : ILibrarySearchable;
