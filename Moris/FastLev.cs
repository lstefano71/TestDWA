using System;
using System.Runtime.CompilerServices;

namespace Fastenshtein
{
  public static class Levenshtein
  {
    /// <summary>
    /// Calculates distance between two spans of potentially different types (e.g. byte vs short).
    /// </summary>
    public static int Distance<S, T>(ReadOnlySpan<S> source, ReadOnlySpan<T> target)
        where S : struct, IEquatable<S>
        where T : struct, IEquatable<T>
    {
      int n = source.Length;
      int m = target.Length;

      if (n == 0) return m;
      if (m == 0) return n;

      unsafe {
        // Stackalloc for speed, fallback to heap for large strings
        if (m < 256) {
          int* costs = stackalloc int[m];
          return InternalCalc(source, target, costs, m);
        } else {
          fixed (int* costs = new int[m]) {
            return InternalCalc(source, target, costs, m);
          }
        }
      }
    }

    unsafe private static int InternalCalc<S, T>(ReadOnlySpan<S> source, ReadOnlySpan<T> target, int* costs, int m)
        where S : struct, IEquatable<S>
        where T : struct, IEquatable<T>
    {
      for (int i = 0; i < m;) costs[i] = ++i;

      for (int i = 0; i < source.Length; i++) {
        int previousCost = i;
        int cost = i;

        // We must convert to int to compare mixed types (e.g. byte(65) == short(65))
        int sVal = ToInt(source[i]);

        for (int j = 0; j < m; j++) {
          int currentCost = cost;
          cost = costs[j];

          int tVal = ToInt(target[j]);

          // Compare integers
          if (sVal != tVal) {
            if (previousCost < currentCost) currentCost = previousCost;
            if (cost < currentCost) currentCost = cost;
            ++currentCost;
          }

          costs[j] = currentCost;
          previousCost = currentCost;
        }
      }
      return costs[m - 1];
    }

    // JIT-Optimized Helper: 
    // In .NET 4.8, the JIT will inline this and delete the dead code branches
    // making it as fast as a direct cast.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ToInt<T>(T val)
    {
      if (typeof(T) == typeof(byte)) return (byte)(object)val;
      if (typeof(T) == typeof(short)) return (short)(object)val;
      if (typeof(T) == typeof(ushort)) return (ushort)(object)val;
      if (typeof(T) == typeof(int)) return (int)(object)val;
      if (typeof(T) == typeof(char)) return (char)(object)val;
      return 0; // Should not happen given your usage
    }
  }
}