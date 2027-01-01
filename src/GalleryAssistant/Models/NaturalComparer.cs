using System;
using System.Collections.Generic;

namespace GalleryAssistant.Models
{
    public sealed class NaturalComparer : IComparer<string>
    {
        public static readonly NaturalComparer Instance = new NaturalComparer();

        public int Compare(string x, string y)
        {
            if (ReferenceEquals(x, y)) return 0;
            if (x == null) return -1;
            if (y == null) return 1;

            int i = 0, j = 0;
            while (i < x.Length && j < y.Length)
            {
                bool xDigit = char.IsDigit(x[i]);
                bool yDigit = char.IsDigit(y[j]);
                if (xDigit && yDigit)
                {
                    int xStart = i, yStart = j;
                    while (i < x.Length && char.IsDigit(x[i])) i++;
                    while (j < y.Length && char.IsDigit(y[j])) j++;
                    string xNum = x.Substring(xStart, i - xStart).TrimStart('0');
                    string yNum = y.Substring(yStart, j - yStart).TrimStart('0');
                    if (xNum.Length != yNum.Length) return xNum.Length.CompareTo(yNum.Length);
                    int numCompare = string.CompareOrdinal(xNum, yNum);
                    if (numCompare != 0) return numCompare;
                }
                else
                {
                    int compare = char.ToUpperInvariant(x[i]).CompareTo(char.ToUpperInvariant(y[j]));
                    if (compare != 0) return compare;
                    i++;
                    j++;
                }
            }
            return (x.Length - i).CompareTo(y.Length - j);
        }
    }
}
