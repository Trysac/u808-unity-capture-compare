#if !NET
namespace System.Runtime.CompilerServices;

/// <summary>Lets records and init accessors compile for netstandard2.1, which lacks this type.</summary>
internal static class IsExternalInit
{
}
#endif
