using System.Reflection;
using System.Text.RegularExpressions;
using Cdax.Core;

namespace Cdax.Tabula.Tests;

public class PrincipalCompatibilityTests
{
    private static readonly DateTimeOffset _t0 = new(2026, 11, 22, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Typed_principals_hash_to_the_same_bytes_as_their_text_form()
    {
        byte[] prev = ChainHasher.GenesisHash();

        byte[] typed = ChainHasher.ComputeHash(ChainId.Default, 1, _t0,
            new PrincipalAction(Principal.User("a"), Principal.Agent("x")), "mod.thing.done", "{}", prev);
        byte[] text = ChainHasher.ComputeHash(ChainId.Default, 1, _t0, "user:a", "agent:x", "mod.thing.done", "{}", prev);
        byte[] soloTyped = ChainHasher.ComputeHash(ChainId.Default, 1, _t0, new PrincipalAction(Principal.Service("d1")), "mod.thing.done", "{}", prev);
        byte[] soloText = ChainHasher.ComputeHash(ChainId.Default, 1, _t0, "service:d1", null, "mod.thing.done", "{}", prev);

        Assert.Equal(text, typed);
        Assert.Equal(soloText, soloTyped);
    }

    [Fact]
    public void Hash_format_is_pinned_so_existing_chains_keep_verifying()
    {
        // Golden vector produced by the string-based hasher before principals were typed (same domain, same field encoding).
        ChainEntry entry = ChainHasher.Append(ChainId.Default, null, _t0, new PrincipalAction(Principal.User("42")), "notes.note.saved", "{}");

        Assert.Equal(_goldenHex, Convert.ToHexString(entry.Hash));
    }

    private const string _goldenHex = "2132A5A075533E320B6AB7A357F54B23AF1DAD98133C222A9760CFBBFA3BF005";

    // Forbidden whole words in public names and XML docs (doc 85 P-01). The allow-list is empty on purpose.
    private static readonly string[] _forbidden =
        ["bazaar", "agent", "agents", "soul", "gc", "gcs", "kanban", "company", "project", "projects", "resibo", "codex"];

    [Fact]
    public void Public_names_and_xml_docs_carry_no_host_vocabulary()
    {
        List<string> texts = [];
        foreach (Assembly assembly in new[] { typeof(ChainEntry).Assembly, typeof(ChainHasher).Assembly })
        {
            foreach (Type type in assembly.GetExportedTypes())
            {
                texts.Add(type.FullName!);
                texts.AddRange(type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly).Select(m => m.Name));
            }

            string xml = Path.Combine(AppContext.BaseDirectory, assembly.GetName().Name + ".xml");
            Assert.True(File.Exists(xml), xml);
            texts.Add(File.ReadAllText(xml));
        }

        string all = string.Join('\n', texts);
        List<string> hits = [];
        foreach (string term in _forbidden)
        {
            hits.AddRange(Regex.Matches(all, $@"\b{term}\b", RegexOptions.IgnoreCase).Select(m => term + ": " + m.Value));
        }

        Assert.Empty(hits);
    }
}
