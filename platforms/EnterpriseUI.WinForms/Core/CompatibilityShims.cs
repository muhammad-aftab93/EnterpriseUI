using System.Collections;
using System.Runtime.CompilerServices;

namespace EnterpriseUI.WinForms
{
    /// <summary>Reference-identity comparer usable on every supported target framework.</summary>
    internal sealed class ObjectReferenceComparer : IEqualityComparer<object?>, IEqualityComparer
    {
        public static readonly ObjectReferenceComparer Instance = new();

        private ObjectReferenceComparer() { }

        public new bool Equals(object? x, object? y) => ReferenceEquals(x, y);

        public int GetHashCode(object? obj) => RuntimeHelpers.GetHashCode(obj!);
    }
}
