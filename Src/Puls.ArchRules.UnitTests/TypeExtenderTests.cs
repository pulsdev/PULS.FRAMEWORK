using System.Collections.Generic;
using System.Reflection;
using Puls.ArchRules.Utilities;
using Xunit;

namespace Puls.ArchRules.UnitTests;

public class TypeExtenderTests
{
    // Self-referencing type — the exact shape that used to trip the depth-10 cutoff and throw
    // StackOverflowException, regardless of how deep any real instance's data actually nests.
    private class SelfReferencingNode
    {
        public string Name { get; }
        public List<SelfReferencingNode> Children { get; }

        public SelfReferencingNode(string name, List<SelfReferencingNode> children)
        {
            Name = name;
            Children = children;
        }
    }

    // Two types referencing each other — a cycle one level removed from direct
    // self-reference, to prove the visited-set catches indirect cycles too, not just A -> A.
    private class MutualNodeA
    {
        public string Label { get; }
        public MutualNodeB Partner { get; }

        public MutualNodeA(string label, MutualNodeB partner)
        {
            Label = label;
            Partner = partner;
        }
    }

    private class MutualNodeB
    {
        public string Label { get; }
        public MutualNodeA Partner { get; }

        public MutualNodeB(string label, MutualNodeA partner)
        {
            Label = label;
            Partner = partner;
        }
    }

    // Ordinary, non-cyclic, genuinely-mutable type (a public settable property) — must still be
    // correctly reported as NOT init-only, proving the cycle-detection change didn't alter
    // behavior for the common, non-recursive case.
    private class MutableLeaf
    {
        public string Value { get; set; } = string.Empty;
    }

    // Ordinary, non-cyclic, genuinely-immutable type — must still be correctly reported as
    // init-only.
    private class ImmutableLeaf
    {
        public string Value { get; }

        public ImmutableLeaf(string value)
        {
            Value = value;
        }
    }

    private class ImmutableContainer
    {
        public ImmutableLeaf Leaf { get; }

        public ImmutableContainer(ImmutableLeaf leaf)
        {
            Leaf = leaf;
        }
    }

    private class MutableContainer
    {
        public MutableLeaf Leaf { get; }

        public MutableContainer(MutableLeaf leaf)
        {
            Leaf = leaf;
        }
    }

    [Fact]
    public void IsInitOnly_SelfReferencingType_DoesNotThrow()
    {
        var exception = Record.Exception(() => typeof(SelfReferencingNode).IsInitOnly());

        Assert.Null(exception);
    }

    [Fact]
    public void IsInitOnly_MutuallyRecursiveTypes_DoesNotThrow()
    {
        var exception = Record.Exception(() => typeof(MutualNodeA).IsInitOnly());

        Assert.Null(exception);
    }

    [Fact]
    public void IsInitOnly_ImmutableNonCyclicType_StillReportsTrue()
    {
        Assert.True(typeof(ImmutableLeaf).IsInitOnly());
        Assert.True(typeof(ImmutableContainer).IsInitOnly());
    }

    [Fact]
    public void IsInitOnly_MutableNonCyclicType_StillReportsFalse()
    {
        Assert.False(typeof(MutableLeaf).IsInitOnly());
        Assert.False(typeof(MutableContainer).IsInitOnly());
    }

    [Fact]
    public void HaveAConstructorMatchesWithFieldsAndPropsNames_SelfReferencingType_DoesNotThrow()
    {
        const BindingFlags bindingFlags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        var exception = Record.Exception(
            () => typeof(SelfReferencingNode).HaveAConstructorMatchesWithFieldsAndPropsNames(bindingFlags));

        Assert.Null(exception);
    }

    [Fact]
    public void HaveAConstructorMatchesWithFieldsAndPropsNames_MutuallyRecursiveTypes_DoesNotThrow()
    {
        const BindingFlags bindingFlags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        var exception = Record.Exception(
            () => typeof(MutualNodeA).HaveAConstructorMatchesWithFieldsAndPropsNames(bindingFlags));

        Assert.Null(exception);
    }

    [Fact]
    public void HaveAConstructorMatchesWithFieldsAndPropsNames_ConstructorMatchesFieldsAndProps_ReportsTrue()
    {
        const BindingFlags bindingFlags = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.Instance;

        Assert.True(typeof(ImmutableLeaf).HaveAConstructorMatchesWithFieldsAndPropsNames(bindingFlags));
    }

    [Fact]
    public void ComplexPropertiesAndFieldsInheritDefiendTypes_SelfReferencingType_DoesNotThrow()
    {
        const BindingFlags bindingFlags = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        var definedTypes = new List<System.Type> { typeof(SelfReferencingNode) };

        var exception = Record.Exception(
            () => typeof(SelfReferencingNode).ComplexPropertiesAndFieldsInheritDefiendTypes(definedTypes, bindingFlags));

        Assert.Null(exception);
    }

    [Fact]
    public void ComplexPropertiesAndFieldsInheritDefiendTypes_MutuallyRecursiveTypes_DoesNotThrow()
    {
        const BindingFlags bindingFlags = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        var definedTypes = new List<System.Type> { typeof(MutualNodeA), typeof(MutualNodeB) };

        var exception = Record.Exception(
            () => typeof(MutualNodeA).ComplexPropertiesAndFieldsInheritDefiendTypes(definedTypes, bindingFlags));

        Assert.Null(exception);
    }

    [Fact]
    public void ComplexPropertiesAndFieldsInheritDefiendTypes_PropertyTypeInDefinedSet_ReportsTrue()
    {
        const BindingFlags bindingFlags = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        var definedTypes = new List<System.Type> { typeof(ImmutableLeaf) };

        Assert.True(typeof(ImmutableContainer).ComplexPropertiesAndFieldsInheritDefiendTypes(definedTypes, bindingFlags));
    }
}
