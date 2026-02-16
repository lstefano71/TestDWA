using Dyalog;
using Dyalog.Interop;

using System;
using System.Runtime.CompilerServices;

namespace Moris
{
  public class TestDWA
  {
    public static Localp Lev(Localp arg)
    {
      var res = new Localp(arg);

      int[] shape;
      bool nested = arg.eltype(1) == ELTYPES.APLPNTR;
      if (nested) {
        shape = arg.shape(1);
      } else {
        shape = new int[Math.Max(arg.rank(1) - 1, 1)];
        if (arg.rank(1) > 1)
          Array.Copy(arg.shape(1), shape, shape.Length);
        else
          shape[0] = 1;
      }

      // Create Result Array
      var r = DWAUtils.MkArray<int>(res, ELTYPES.APLLONG, shape);

      // Setup Crawler
      var args = ArgCrawler.GetCrawler(arg);
      var k = r.Length; // Total items to process

      for (int i = 0; i < k; i++, args.Next()) {
        var t = args.Type();

        // Switch on Left Argument (Source) Type
        switch (arg.eltype(0)) {
          case ELTYPES.APLWCHAR8: {
              var a = DWAUtils.ToReadonlySpan<byte>(arg, 0);
              ProcessRight<byte>(a, t, args, r, i);
            }
            break;
          case ELTYPES.APLWCHAR16: {
              var a = DWAUtils.ToReadonlySpan<short>(arg, 0);
              ProcessRight<short>(a, t, args, r, i);
            }
            break;
          case ELTYPES.APLWCHAR32: {
              var a = DWAUtils.ToReadonlySpan<int>(arg, 0);
              ProcessRight<int>(a, t, args, r, i);
            }
            break;
          default:
            throw new NotSupportedException($"Unsupported type {arg.eltype(0)}");
        }
      }
      return res;
    }

    // Helper to reduce code duplication in the main loop
    private static void ProcessRight<TSource>(ReadOnlySpan<TSource> a, ELTYPES typeRight, ICrawler args, Span<int> r, int index)
         where TSource : struct, IEquatable<TSource>
    {
      switch (typeRight) {
        case ELTYPES.APLWCHAR8:
        case ELTYPES.APLSINT:
          var b1 = args.Current<byte>();
          r[index] = Fastenshtein.Levenshtein.Distance(a, b1);
          break;
        case ELTYPES.APLWCHAR16:
        case ELTYPES.APLINTG:
          var b2 = args.Current<short>();
          r[index] = Fastenshtein.Levenshtein.Distance(a, b2);
          break;
        case ELTYPES.APLWCHAR32:
        case ELTYPES.APLLONG:
          var b3 = args.Current<int>();
          r[index] = Fastenshtein.Levenshtein.Distance(a, b3);
          break;
      }
    }
  }

  interface ICrawler
  {
    ELTYPES Type();
    ReadOnlySpan<T> Current<T>() where T : struct, IEquatable<T>;
    void Next();
  }

  class ArgCrawler
  {
    class NestedCrawler : ICrawler
    {
      private readonly Localp _arg;
      private readonly int[] _offset = new int[2] { 1, 0 };
      public NestedCrawler(Localp arg) { _arg = arg; }

      public ReadOnlySpan<T> Current<T>() where T : struct, IEquatable<T>
      {
        return DWAUtils.ToReadonlySpan<T>(_arg, _offset);
      }

      ELTYPES ICrawler.Type() { return _arg.eltype(_offset); }
      public void Next() { _offset[1]++; }
    }

    class MatrixCrawler : ICrawler
    {
      private readonly Localp _arg;
      private int _stride;
      private int _length;
      private IntPtr _current;

      public MatrixCrawler(Localp arg)
      {
        _arg = arg;
        if (arg.rank(1) < 2)
          _length = arg.bound(1);
        else {
          var shape = arg.shape(1);
          _length = shape[shape.Length - 1];
        }

        // Stride is usually bytes to skip to next row
        _stride = _length * DWAUtils.ElSize(arg, 1);
        _current = arg.data(1);
      }

      unsafe public ReadOnlySpan<T> Current<T>() where T : struct, IEquatable<T>
      {
        var r = new ReadOnlySpan<T>(_current.ToPointer(), _length);

        // --- FIX STARTS HERE ---
        // Efficiently determine the 'space' value for type T.
        // The JIT compiler removes the branches that don't match T.
        T space = default;
        if (typeof(T) == typeof(byte)) space = (T)(object)(byte)32;
        else if (typeof(T) == typeof(short)) space = (T)(object)(short)32;
        else if (typeof(T) == typeof(int)) space = (T)(object)(int)32;

        // Trim trailing spaces
        int c = r.Length;
        while (c > 0 && r[c - 1].Equals(space)) {
          c--;
        }
        return r.Slice(0, c);
        // --- FIX ENDS HERE ---
      }

      ELTYPES ICrawler.Type() { return _arg.eltype(1); }
      public void Next() { _current = IntPtr.Add(_current, _stride); }
    }

    static public ICrawler GetCrawler(Localp arg)
    {
      return (arg.eltype(1) == ELTYPES.APLPNTR)
          ? (ICrawler)new NestedCrawler(arg)
          : new MatrixCrawler(arg);
    }
  }

  // --- Fixed Levenshtein for Mixed Types ---
  

  // (Keeping your DWAUtils as provided...)
  static class DWAUtils
  {
    unsafe public static ReadOnlySpan<T> ToReadonlySpan<T>(Localp localp)
    {
      return new ReadOnlySpan<T>(localp.data().ToPointer(), localp.bound());
    }
    unsafe public static ReadOnlySpan<T> ToReadonlySpan<T>(Localp localp, int offset)
    {
      return new ReadOnlySpan<T>(localp.data(offset).ToPointer(), localp.bound(offset));
    }
    unsafe public static ReadOnlySpan<T> ToReadonlySpan<T>(Localp localp, int[] offset)
    {
      return new ReadOnlySpan<T>(localp.data(offset).ToPointer(), localp.bound(offset));
    }

    unsafe public static Span<T> MkArray<T>(Localp lp, ELTYPES eltype, int bound)
    {
      return new Span<T>(lp.mkarray(eltype, bound).ToPointer(), bound);
    }

    unsafe public static Span<T> MkArray<T>(Localp lp, ELTYPES eltype, int[] shape)
    {
      int res = 1;
      for (int i = 0; i < shape.Length; i++) res *= shape[i];
      return new Span<T>(lp.mkarray(eltype, shape).ToPointer(), res);
    }

    static public int ElSize(Localp arg, int offset)
    {
      switch (arg.eltype(offset)) {
        case ELTYPES.APLWCHAR8:
        case ELTYPES.APLSINT: return 1;
        case ELTYPES.APLWCHAR16:
        case ELTYPES.APLINTG: return 2;
        case ELTYPES.APLWCHAR32:
        case ELTYPES.APLLONG: return 4;
        default: throw new NotSupportedException($"Unsupported type {arg.eltype(offset)}");
      }
    }
  }
}
