"""Enforce project boundaries independently of implementation details."""
import sys
import unittest
import xml.etree.ElementTree as ET
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from generate_project import ROOT, PREFIX

class ArchitectureTests(unittest.TestCase):
    def setUp(self):
        self.projects = {path.stem: path for path in ROOT.glob(f"{PREFIX}.*/*.csproj")}
        self.graph = {}
        for name, path in self.projects.items():
            tree = ET.parse(path)
            self.graph[name] = {Path(ref.attrib['Include'].replace('\\', '/')).stem
                                for ref in tree.findall('.//ProjectReference')}

    def dependencies(self, name, visiting=None):
        visiting = set() if visiting is None else visiting
        self.assertNotIn(name, visiting, f"Project dependency cycle through {name}")
        result = set(self.graph.get(name, set()))
        for dependency in list(result):
            result.update(self.dependencies(dependency, visiting | {name}))
        return result

    def test_project_graph_is_acyclic(self):
        for name in self.graph:
            self.dependencies(name)

    def test_domain_has_no_adapter_or_host_dependencies(self):
        name = f"{PREFIX}.Domain"
        self.assertEqual({f"{PREFIX}.Results"}, self.dependencies(name))
        packages = {node.attrib['Include'] for node in ET.parse(self.projects[name]).findall('.//PackageReference')}
        self.assertEqual({'MediatR.Contracts'}, packages)

    def test_application_has_no_persistence_or_identity_adapter_dependencies(self):
        dependencies = self.dependencies(f"{PREFIX}.Application")
        for suffix in ['API', 'Infrastructure', 'Identity', 'EntityFrameworkCore', 'Redis', 'OpenTelemetry']:
            self.assertNotIn(f"{PREFIX}.{suffix}", dependencies)

    def test_adapters_depend_on_inward_contracts(self):
        self.assertIn(f"{PREFIX}.Application", self.dependencies(f"{PREFIX}.Identity"))
        self.assertIn(f"{PREFIX}.Domain", self.dependencies(f"{PREFIX}.EntityFrameworkCore"))

if __name__ == '__main__':
    unittest.main()
