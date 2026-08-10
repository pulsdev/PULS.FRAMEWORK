using Puls.ArchRules;
using Xunit;

namespace Puls.ArchRules.UnitTests;

public class GraphTests
{
    [Fact]
    public void IsCyclic_AcyclicGraph_ReturnsFalse()
    {
        // 0 -> 1 -> 2, no cycle
        var graph = new Graph(3);
        graph.AddEdge(0, 1);
        graph.AddEdge(1, 2);

        Assert.False(graph.IsCyclic());
    }

    [Fact]
    public void IsCyclic_SelfLoop_ReturnsTrue()
    {
        // 0 -> 0, the exact shape a self-referencing type's own property produces
        var graph = new Graph(1);
        graph.AddEdge(0, 0);

        Assert.True(graph.IsCyclic());
    }

    [Fact]
    public void IsCyclic_MultiNodeCycle_ReturnsTrue()
    {
        // 0 -> 1 -> 2 -> 0
        var graph = new Graph(3);
        graph.AddEdge(0, 1);
        graph.AddEdge(1, 2);
        graph.AddEdge(2, 0);

        Assert.True(graph.IsCyclic());
    }

    [Fact]
    public void FindCycleNodes_AcyclicGraph_ReturnsEmpty()
    {
        var graph = new Graph(3);
        graph.AddEdge(0, 1);
        graph.AddEdge(1, 2);

        var cycleNodes = graph.FindCycleNodes();

        Assert.Empty(cycleNodes);
    }

    [Fact]
    public void FindCycleNodes_SelfLoop_ReturnsTheSingleNode()
    {
        // The exact case that used to surface as a bare, unattributed exception —
        // a self-referencing type (e.g. Node.Children: List<Node>) is one node, one self-edge.
        var graph = new Graph(1);
        graph.AddEdge(0, 0);

        var cycleNodes = graph.FindCycleNodes();

        Assert.Equal(new HashSet<int> { 0 }, cycleNodes);
    }

    [Fact]
    public void FindCycleNodes_MultiNodeCycle_ReturnsAllNodesInTheCycle()
    {
        // 0 -> 1 -> 2 -> 1 (2 and 1 cycle; 0 is upstream but not part of the cycle itself)
        var graph = new Graph(3);
        graph.AddEdge(0, 1);
        graph.AddEdge(1, 2);
        graph.AddEdge(2, 1);

        var cycleNodes = graph.FindCycleNodes();

        Assert.Equal(new HashSet<int> { 1, 2 }, cycleNodes);
    }

    [Fact]
    public void FindCycleNodes_DoesNotFlagNodesOutsideTheCycle()
    {
        // 0 -> 1, 2 -> 2 (an unrelated node 0/1 pair plus an isolated self-loop at 2)
        var graph = new Graph(3);
        graph.AddEdge(0, 1);
        graph.AddEdge(2, 2);

        var cycleNodes = graph.FindCycleNodes();

        Assert.DoesNotContain(0, cycleNodes);
        Assert.DoesNotContain(1, cycleNodes);
        Assert.Contains(2, cycleNodes);
    }
}
