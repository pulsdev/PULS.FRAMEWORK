using System.Linq;

namespace Puls.ArchRules.Application.Queries.Queries
{
    class QueryResultConnectionsShouldNotBeCyclic : ArchRule
    {
        internal override void Check()
        {
            var types = ApplicationDefinedTypes
                .ToList();

            var graph = BuildGraph(types);

            // Routed through AssertFailingTypes (like every other rule) instead of throwing a
            // bare ArchitectureException(""): reports which type(s) actually formed the cycle,
            // and lets RuleEngine.IgnoredRules exempt a specific type from just this rule — e.g.
            // an intentionally self-referencing tree DTO, as opposed to an accidental cycle
            // between otherwise-unrelated query-result types (the failure mode this rule exists
            // to catch).
            var cycleNodes = graph.FindCycleNodes();
            var cyclicTypes = cycleNodes.Select(i => types[i]);

            AssertFailingTypes(cyclicTypes);
        }
    }
}
