// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Lucene.Net.Analysis.Standard;
using Lucene.Net.Documents;
using Lucene.Net.Index;
using Lucene.Net.QueryParsers.Classic;
using Lucene.Net.Search;
using Lucene.Net.Store;
using Lucene.Net.Util;
using Directory = System.IO.Directory;
using Lock = System.Threading.Lock;

namespace Aurena.Infrastructure.Search;

// One instance == one Lucene index over one doc type. The index-type-agnostic plumbing (writer/reader
// lifecycle, prefix+fuzzy query, upsert/delete-by-id-term, resumable id-diff) lives here once; callers
// (album, retro, …) wrap it with their own typed surface. Deals in strings — callers convert their
// typed ids — so it has no dependency on any plugin's id types.
public sealed class LuceneTextIndex : IDisposable
{
    private const LuceneVersion AppLuceneVersion = LuceneVersion.LUCENE_48;

    private readonly FSDirectory _directory;
    private readonly Lock _sync = new();
    private readonly IndexWriter _writer;
    private DirectoryReader _reader;
    private IndexSearcher _searcher;

    // Opens (creating if absent) the index at {indexRoot}/{indexName}.
    public LuceneTextIndex(string indexRoot, string indexName)
    {
        _directory = OpenIndexDirectory(indexRoot, indexName);
        _writer = CreateWriter(_directory);
        _reader = DirectoryReader.Open(_writer, true);
        _searcher = new IndexSearcher(_reader);
    }

    public void Dispose()
    {
        _writer.Dispose();
        _reader.Dispose();
        _directory.Dispose();
    }

    // Stages an upsert keyed by the id term (idField holds the id verbatim as an exact-match
    // StringField). Call Commit once after a batch to make the writes visible.
    public void Upsert(string idField, string id, IReadOnlyList<LuceneField> fields)
    {
        var document = new List<IIndexableField>(fields.Count + 1)
        {
            new StringField(idField, id, Field.Store.YES)
        };

        foreach (var field in fields)
        {
            document.Add(field.Tokenized
                ? new TextField(field.Name, field.Value, Field.Store.YES)
                : new StringField(field.Name, field.Value, Field.Store.YES));
        }

        lock (_sync)
        {
            _writer.UpdateDocument(new Term(idField, id), document);
        }
    }

    // Stages a delete-by-id-term. Call Commit once after a batch.
    public void Delete(string idField, string id)
    {
        lock (_sync)
        {
            _writer.DeleteDocuments(new Term(idField, id));
        }
    }

    // Truncates the index — drops every document, then commits so reads see an empty index. Uses
    // Lucene's native delete-all rather than removing the index files, because the directory is held
    // open by this live writer for the app's lifetime; deleting files underneath it would fight the
    // write lock. Callers re-populate afterwards (the resumable build treats every id as absent again).
    public void Clear()
    {
        lock (_sync)
        {
            _writer.DeleteAll();
            _writer.Commit();
            RefreshSearcher();
        }
    }

    // Commits staged writes and refreshes the searcher so subsequent reads see them.
    public void Commit()
    {
        lock (_sync)
        {
            _writer.Commit();
            RefreshSearcher();
        }
    }

    // Prefix+fuzzy multi-field search (lower-cased to match the StandardAnalyzer-lowercased index,
    // escaped). Returns the stored fields of each hit so callers can read ids back.
    public IReadOnlyList<IReadOnlyDictionary<string, string>> Search(
        string terms, IReadOnlyList<string> searchFields, int max = 20)
    {
        if (string.IsNullOrWhiteSpace(terms))
        {
            return [];
        }

        var tokens = terms.Split([' ', ',', ';'], StringSplitOptions.RemoveEmptyEntries);
        var results = new List<IReadOnlyDictionary<string, string>>();

        lock (_sync)
        {
            RefreshSearcher();

            var booleanQuery = new BooleanQuery();
            foreach (var token in tokens)
            {
                // PrefixQuery/FuzzyQuery are not analyzed, so a capitalised term would otherwise miss
                // against the lowercased index — lower-case to match.
                var escaped = QueryParserBase.Escape(token.ToLowerInvariant());

                foreach (var field in searchFields)
                {
                    booleanQuery.Add(new PrefixQuery(new Term(field, escaped))
                    {
                        Boost = 1.5f
                    }, Occur.SHOULD);
                    booleanQuery.Add(new FuzzyQuery(new Term(field, escaped), 1)
                    {
                        Boost = 1.0f
                    }, Occur.SHOULD);
                }
            }

            var hits = _searcher.Search(booleanQuery, max).ScoreDocs;
            foreach (var hit in hits)
            {
                var foundDoc = _searcher.Doc(hit.Doc);
                var stored = new Dictionary<string, string>();
                foreach (var field in foundDoc.Fields)
                {
                    stored[field.Name] = field.GetStringValue();
                }

                results.Add(stored);
            }
        }

        return results;
    }

    // Resumable id-diff: which of these ids are already present (and live) in the index. Each id is a
    // single term seek (fast even on a many-segment index), and a term whose only doc is deleted is
    // treated as absent — so a deleted item's lingering term doesn't mask a needed re-index.
    public IReadOnlySet<string> GetIndexedIds(string idField, IReadOnlyCollection<string> candidates)
    {
        var present = new HashSet<string>();
        if (candidates.Count == 0)
        {
            return present;
        }

        lock (_sync)
        {
            RefreshSearcher();

            var terms = MultiFields.GetTerms(_reader, idField);
            if (terms is null)
            {
                return present;
            }

            var liveDocs = MultiFields.GetLiveDocs(_reader);
            var termsEnum = terms.GetEnumerator();
            DocsEnum? docs = null;

            foreach (var id in candidates)
            {
                if (!termsEnum.SeekExact(new BytesRef(id)))
                {
                    continue;
                }

                docs = termsEnum.Docs(liveDocs, docs);
                if (docs.NextDoc() != DocIdSetIterator.NO_MORE_DOCS)
                {
                    present.Add(id);
                }
            }
        }

        return present;
    }

    private static FSDirectory OpenIndexDirectory(string indexRoot, string name)
    {
        var path = Path.Combine(indexRoot, name);
        var directory = Directory.CreateDirectory(path);
        return FSDirectory.Open(directory);
    }

    private static IndexWriter CreateWriter(FSDirectory directory)
    {
        // A hard crash can leave a stale write.lock behind; clearing it keeps search from being
        // dead-on-arrival next launch. Safe because the app is single-instance.
        if (IndexWriter.IsLocked(directory))
        {
            IndexWriter.Unlock(directory);
        }

        return new IndexWriter(directory,
            new IndexWriterConfig(AppLuceneVersion, new StandardAnalyzer(AppLuceneVersion)));
    }

    private void RefreshSearcher()
    {
        var newReader = DirectoryReader.OpenIfChanged(_reader, _writer, true);
        if (newReader is null)
        {
            return;
        }

        _reader.Dispose();
        _reader = newReader;
        _searcher = new IndexSearcher(_reader);
    }
}

// Tokenized=true → TextField (analyzed, searchable); false → StringField (stored exact key).
public readonly record struct LuceneField(string Name, string Value, bool Tokenized);