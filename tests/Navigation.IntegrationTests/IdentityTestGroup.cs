using Xunit;

namespace Navigation.IntegrationTests;

[CollectionDefinition("Identity")]
public sealed class IdentityTestGroup : ICollectionFixture<IdentityFixture>
{
}
