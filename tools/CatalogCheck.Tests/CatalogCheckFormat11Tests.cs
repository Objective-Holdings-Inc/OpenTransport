using System.Text.Json.Nodes;
using OpenTransport.Validation;

namespace CatalogCheck.Tests;

/// <summary>The rules of catalog format 1.1: types by namespace and name, and escaped Dart identifiers.</summary>
internal sealed partial class CatalogCheckTests
{
    private static string Format11(IEnumerable<string> types) =>
        Catalog(types).Replace("\"format\":\"1.0\"", "\"format\":\"1.1\"", StringComparison.Ordinal);

    private static string In(string space, string entry) => $$"""{"namespace":"{{space}}",{{entry[1..]}}""";

    private static string Enumeration(string name, params string[] members) =>
        $$"""{"name":"{{name}}","entry":"enum","underlying":"int32","members":[{{string.Join(",", members.Select((m, i) => $$"""{"name":"{{m}}","value":{{i}}}"""))}}]}""";

    private static string DriftToNextMinor(string previous, string current) =>
        Pairs(
            MergedDocumentRules.CheckCatalogDrift(
                previous,
                current.Replace("\"version\":\"1.0\"", "\"version\":\"1.1\"", StringComparison.Ordinal)
            )
        );

    [Test]
    public async Task ADartIdentifierThatFormat10RefusesIsAcceptedInFormat11()
    {
        string[] types = [Obj("Holder", ("int", "int32"), ("new", "int32")), Enumeration("Word", "Name", "values")];

        await Assert
            .That(Pairs(Checker.Check(Catalog(types))))
            .IsEqualTo(
                "reserved-word@/types/0/members/0/name\nreserved-word@/types/0/members/1/name\n"
                    + "reserved-member-name@/types/1/members/0/name\nreserved-member-name@/types/1/members/1/name"
            );
        await Assert.That(Pairs(Checker.Check(Format11(types.Select(t => In("A", t)))))).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task TheWireMemberNamesOfADartEnumAreAcceptedInBothFormats()
    {
        var word = Enumeration("Word", "WireValue", "WireName");

        await Assert.That(Pairs(Checker.Check(Catalog([word])))).IsEqualTo(string.Empty);
        await Assert.That(Pairs(Checker.Check(Format11([In("A", word)])))).IsEqualTo(string.Empty);
    }

    [Test]
    [Arguments("New", false, "new$")]
    [Arguments("new", false, "new$")]
    [Arguments("Int", false, "int$")]
    [Arguments("Name", true, "name$")]
    [Arguments("name", false, "name")]
    [Arguments("Values", false, "values")]
    [Arguments("HashCode", true, "hashCode$")]
    [Arguments("WireValue", true, "wireValue$")]
    [Arguments("WireName", true, "wireName$")]
    [Arguments("WireValue", false, "wireValue")]
    [Arguments("Newest", false, "newest")]
    public async Task ADartIdentifierIsTheLoweredNameWithADollarWhenTheTableHoldsIt(
        string name,
        bool enumConstant,
        string identifier
    ) => await Assert.That(TypeRules.DartIdentifier(name, enumConstant)).IsEqualTo(identifier);

    [Test]
    public async Task TheDartIdentifierFileHoldsOneHundredAndEightySixCases()
    {
        var cases = JsonNode.Parse(Repository.DartIdentifiersText)!["cases"]!.AsArray();

        await Assert.That(cases.Count).IsEqualTo(186);
    }

    [Test]
    public async Task OneNameInTwoNamespacesIsTwoTypesAndOneNameAtTwoAritiesIsNot()
    {
        var generic = Template("Item", "\"T\"", ("value", "T"));

        await Assert
            .That(Pairs(Checker.Check(Format11([In("A", Obj("Item")), In("B", Obj("Item"))]))))
            .IsEqualTo(string.Empty);
        await Assert
            .That(Pairs(Checker.Check(Format11([In("A", Obj("Item")), In("A", generic)]))))
            .IsEqualTo("duplicate-type-name@/types/1/name");
    }

    [Test]
    public async Task AReleaseThatMovesToFormat11AndChangesAMemberIsDrift() =>
        await Assert
            .That(
                DriftToNextMinor(
                    Catalog([Obj("Item", ("title", "string"))]),
                    Format11([In("A", Obj("Item", ("title", "int32")))])
                )
            )
            .IsEqualTo("changed-type@/types/0");

    [Test]
    public async Task ATypeThatMovesNamespaceInFormat11IsRemoved() =>
        await Assert
            .That(DriftToNextMinor(Format11([In("A", Obj("Item"))]), Format11([In("B", Obj("Item"))])))
            .IsEqualTo("removed-type@/types/0");

    [Test]
    public async Task TheValidationLibraryPacksTheSpecSchemaByteForByte()
    {
        var spec = await File.ReadAllBytesAsync(Path.Combine(Root, "spec", "catalog.schema.json"))
            .ConfigureAwait(false);
        var packed = await File.ReadAllBytesAsync(
                Path.Combine(Root, "src", "OpenTransport.Validation", "Schemas", "catalog.schema.json")
            )
            .ConfigureAwait(false);

        await Assert.That(Convert.ToHexString(packed)).IsEqualTo(Convert.ToHexString(spec));
    }
}
