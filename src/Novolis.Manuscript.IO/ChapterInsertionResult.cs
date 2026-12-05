using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Novolis.Manuscript.IO;

/// <summary>Absolute path of the new document and old-to-new paths of existing documents that moved.</summary>
public sealed record ChapterInsertionResult(string InsertedPath, IReadOnlyDictionary<string, string> RenamedPaths);
