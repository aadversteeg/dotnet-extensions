using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using Ave.Extensions.Documents.Core;

namespace Ave.Extensions.Documents.Fonts.OpenType;

/// <summary>
/// The part GSUB and GPOS share (OpenType spec, "OpenType Layout Common Table Formats"): a script list that says,
/// per script and language system, which features exist; a feature list that says which lookups implement each
/// feature; and the lookup list itself.
/// </summary>
/// <param name="Scripts">The script list.</param>
/// <param name="Features">The feature list, indexed by the language systems.</param>
/// <param name="Lookups">The lookup list, indexed by the features.</param>
public sealed record LayoutTable(ValueList<ScriptTable> Scripts, ValueList<FeatureTable> Features, ValueList<Lookup> Lookups)
{
    /// <summary>The table of a font that has none: no scripts, features or lookups.</summary>
    public static LayoutTable Empty { get; } = new([], [], []);

    /// <summary>The default script tag, used when the font has no entry for the text's script.</summary>
    public const string DefaultScript = "DFLT";

    /// <summary>About the most selections of lookups kept per table (see <see cref="LookupsFor"/>); further ones are
    /// computed on each call.</summary>
    internal const int MaxKeptSelections = 256;

    /// <summary>The selections of lookups made for each table, kept as long as the table lives.</summary>
    private static readonly ConditionalWeakTable<LayoutTable, Selections> Kept = [];

    /// <summary>
    /// The lookups that implement <paramref name="features"/> for a script, in lookup-list order: "During text
    /// processing, a client applies a lookup to each glyph in the string before moving to the next lookup", and
    /// lookups are taken in the order of the lookup list (OpenType spec, "LookupList table"). When the font does not
    /// list the script, it falls back as HarfBuzz does (hb-ot-layout.cc, <c>hb_ot_layout_table_select_script</c>):
    /// to <see cref="DefaultScript"/> (OpenType spec, "ScriptList table": the DFLT script table is the one to use when the
    /// text's script has none), then to <c>dflt</c>, which many fonts use by mistake, then to <c>latn</c>, where
    /// some old fonts put all their features. The language system is the script's default one, and its required
    /// feature, if any, is always included ("Language system table").
    /// </summary>
    /// <param name="script">The OpenType script tag, for example <c>latn</c>.</param>
    /// <param name="features">The feature tags to apply, for example <c>liga</c>.</param>
    /// <returns>The lookups; empty when the font has none of the scripts tried.</returns>
    /// <remarks>The answer for a script and a set of features is kept with the table and given again for the same script
    /// and a set with the same of the table's feature tags in it, about <see cref="MaxKeptSelections"/> of them per table:
    /// an answer is kept while fewer than that many are, and the count is checked before the answer is added, so threads
    /// that add at the same moment may each keep one more (at most <see cref="MaxKeptSelections"/> − 1 plus the number of
    /// those threads). A table is shared by every render of its font, at the same time too; the kept answers are immutable
    /// and the store that holds them is safe for concurrent use.</remarks>
    public ImmutableArray<Lookup> LookupsFor(string script, IReadOnlySet<string> features) =>
        Kept.GetValue(this, static table => new Selections(table)).LookupsFor(script, features);

    /// <summary>The lookups of <see cref="LookupsFor"/>, computed.</summary>
    private ImmutableArray<Lookup> SelectLookups(string script, IReadOnlySet<string> features)
    {
        return [.. SelectedFeatures(script, features)
            .SelectMany(index => Features[index].LookupIndices)
            .Where(index => index < Lookups.Count)
            .Distinct()
            .Order()
            .Select(index => Lookups[index])];
    }

    /// <summary>
    /// The features of <see cref="LookupsFor"/>: the script's default language system's features whose tags are asked
    /// for, and its required feature, each feature index once. A language system may list one feature index many
    /// times, and walking its lookup list once per listing would multiply the work by numbers the file chooses.
    /// </summary>
    /// <param name="script">The OpenType script tag.</param>
    /// <param name="features">The feature tags to apply.</param>
    /// <returns>The feature indices, each once, in the order the language system lists them.</returns>
    public IEnumerable<int> SelectedFeatures(string script, IReadOnlySet<string> features)
    {
        var table = FallbackOrder(script).Select(tag => Scripts.FirstOrDefault(found => found.Tag == tag)).FirstOrDefault(found => found is not null);
        if (table?.DefaultLanguage is not { } language)
        {
            return [];
        }

        return language.FeatureIndices
            .Where(index => index < Features.Count && features.Contains(Features[index].Tag))
            .Concat(language.RequiredFeature is { } required && required < Features.Count ? [required] : [])
            .Distinct();
    }

    /// <summary>The script tags tried in turn for <paramref name="script"/> (see <see cref="LookupsFor"/>).</summary>
    private static string[] FallbackOrder(string script) => [script, DefaultScript, "dflt", "latn"];

    /// <summary>The selections of lookups made for one table. The lookups depend on a set of features only through which
    /// of the table's feature tags it contains, so that is the key, with the script: one character per tag.</summary>
    private sealed class Selections(LayoutTable table)
    {
        private readonly string[] _tags = [.. table.Features.Select(feature => feature.Tag).Distinct(StringComparer.Ordinal)];
        private readonly ConcurrentDictionary<(string Script, string Tags), ImmutableArray<Lookup>> _lookups = new();
        private int _count;

        public ImmutableArray<Lookup> LookupsFor(string script, IReadOnlySet<string> features)
        {
            var key = (script, string.Create(_tags.Length, (_tags, features), static (span, state) =>
            {
                for (var i = 0; i < span.Length; i++)
                {
                    span[i] = state.features.Contains(state._tags[i]) ? '1' : '0';
                }
            }));
            if (_lookups.TryGetValue(key, out var kept))
            {
                return kept;
            }

            var lookups = table.SelectLookups(script, features);
            if (Volatile.Read(ref _count) < MaxKeptSelections && _lookups.TryAdd(key, lookups))
            {
                Interlocked.Increment(ref _count);
                return lookups;
            }

            return _lookups.TryGetValue(key, out kept) ? kept : lookups;
        }
    }
}
