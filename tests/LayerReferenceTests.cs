using System.Xml.Linq;
using Xunit;

namespace Navigation.Tests;

public sealed class LayerReferenceTests
{
    [Fact]
    public void ServiceProjectsKeepTheirDependenciesInsideTheBoundary()
    {
        string service = typeof(LayerReferenceTests).Assembly.GetName().Name!.Split('.')[1];
        string host = service == "Rewards" ? "Worker" : "Api";
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "NavigationPlatform.slnx")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        var prefix = $"Navigation.{service}.";
        var folder = Path.Combine(root.FullName, "src", service);

        XElement ReadProject(string layer)
        {
            var project = prefix + layer;
            return XElement.Load(Path.Combine(folder, project, project + ".csproj"));
        }

        void AssertReferences(string layer, params string[] expected)
        {
            var actual = ReadProject(layer).Descendants("ProjectReference")
                .Select(reference => Path.GetFileNameWithoutExtension(reference.Attribute("Include")!.Value));
            Assert.Equal(expected.Order(StringComparer.Ordinal), actual.Order(StringComparer.Ordinal));
        }

        AssertReferences("Domain");
        Assert.Empty(ReadProject("Domain").Descendants("PackageReference"));
        AssertReferences("Application", prefix + "Domain", "Navigation.Contracts");
        AssertReferences("Infrastructure", prefix + "Application", prefix + "Domain", "Navigation.Contracts");
        AssertReferences(host, prefix + "Application", prefix + "Infrastructure");
    }
}
