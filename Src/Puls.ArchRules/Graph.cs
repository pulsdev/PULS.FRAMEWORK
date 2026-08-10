using System.Collections.Generic;
using System.Linq;

namespace Puls.ArchRules
{
    internal class Graph
    {
        private int V;
        private List<int>[] adj;

        public Graph(int v)
        {
            V = v;
            adj = new List<int>[v];
            for (int i = 0; i < v; ++i)
            {
                adj[i] = new List<int>();
            }
        }

        public void AddEdge(int v, int w)
        {
            adj[v].Add(w);
        }

        public bool IsCyclic()
        {
            bool[] visited = new bool[V];
            bool[] recStack = new bool[V];

            for (int i = 0; i < V; i++)
            {
                if (Dfs(i, visited, recStack))
                {
                    return true;
                }
            }

            return false;
        }

        // Same DFS as IsCyclic, but returns which node indices actually take part in a detected
        // cycle instead of a bare bool — lets a caller report which type(s) formed the cycle,
        // rather than an unattributed failure. Stops at the first cycle found (matching
        // IsCyclic's own short-circuit behavior); does not enumerate every cycle in the graph.
        public HashSet<int> FindCycleNodes()
        {
            bool[] visited = new bool[V];
            bool[] recStack = new bool[V];
            var path = new List<int>();

            for (int i = 0; i < V; i++)
            {
                var cycle = DfsCollectCycle(i, visited, recStack, path);
                if (cycle is not null)
                {
                    return cycle;
                }
            }

            return new HashSet<int>();
        }

        private HashSet<int> DfsCollectCycle(int i, bool[] visited, bool[] recursiveStack, List<int> path)
        {
            if (recursiveStack[i])
            {
                var cycleStart = path.IndexOf(i);
                var cycleNodes = new HashSet<int>(path.Skip(cycleStart));
                cycleNodes.Add(i);
                return cycleNodes;
            }

            if (visited[i])
            {
                return null;
            }

            visited[i] = true;
            recursiveStack[i] = true;
            path.Add(i);

            foreach (int child in adj[i])
            {
                var cycle = DfsCollectCycle(child, visited, recursiveStack, path);
                if (cycle is not null)
                {
                    return cycle;
                }
            }

            recursiveStack[i] = false;
            path.RemoveAt(path.Count - 1);

            return null;
        }

        private bool Dfs(int i, bool[] visited, bool[] recursiveStack)
        {
            if (recursiveStack[i])
            {
                return true;
            }

            if (visited[i])
            {
                return false;
            }

            visited[i] = true;

            recursiveStack[i] = true;
            var children = adj[i];

            foreach (int child in children)
            {
                if (Dfs(child, visited, recursiveStack))
                {
                    return true;
                }
            }

            recursiveStack[i] = false;

            return false;
        }
    }
}
