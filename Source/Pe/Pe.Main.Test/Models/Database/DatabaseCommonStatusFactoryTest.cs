using System;
using ContentTypeTextNet.Pe.Bridge.Models.Data;
using ContentTypeTextNet.Pe.Bridge.Plugin;
using ContentTypeTextNet.Pe.Library.Provider;
using ContentTypeTextNet.Pe.Main.Models.Data;
using ContentTypeTextNet.Pe.Main.Models.Database;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace ContentTypeTextNet.Pe.Main.Test.Models.Database
{
    public class DatabaseCommonStatusFactoryTest
    {
        private sealed class TestEnvironmentProvider: EnvironmentProvider
        {
            public override string UserName { get; } = "test-user";
        }

        [Fact]
        public void CreateCurrentAccount_アプリケーション情報を設定する_Test()
        {
            var factory = new DatabaseCommonStatusFactory(new TestEnvironmentProvider(), TimeProvider.System);
            var first = factory.CreateCurrentAccount();
            var second = factory.CreateCurrentAccount();
            var dto = new SetupDto();

            first.WriteCommonTo(dto);

            Assert.NotSame(first, second);
            Assert.Equal("test-user", dto.CreatedAccount);
            Assert.Equal("test-user", dto.UpdatedAccount);
            Assert.Equal(typeof(DatabaseCommonStatusFactory).Assembly.GetName().Name, dto.CreatedProgramName);
            Assert.Equal(typeof(DatabaseCommonStatusFactory).Assembly.GetName().Version, dto.CreatedProgramVersion);
            Assert.Equal(dto.CreatedProgramName, dto.UpdatedProgramName);
            Assert.Equal(dto.CreatedProgramVersion, dto.UpdatedProgramVersion);
            Assert.Equal(dto.CreatedTimestamp, dto.UpdatedTimestamp);
            Assert.Equal(DateTimeKind.Utc, dto.CreatedTimestamp.Kind);
        }

        [Fact]
        public void 共通ステータス_注入時計のUTC日時を書き込む_Test()
        {
            var initial = new DateTimeOffset(2024, 5, 6, 7, 8, 9, TimeSpan.Zero);
            var timeProvider = new FakeTimeProvider(initial);
            var factory = new DatabaseCommonStatusFactory(new TestEnvironmentProvider(), timeProvider);
            var status = factory.CreateCurrentAccount();
            var dto = new SetupDto();

            status.WriteCreateTo(dto);
            Assert.Equal(initial.UtcDateTime, dto.CreatedTimestamp);
            Assert.Equal(DateTimeKind.Utc, dto.CreatedTimestamp.Kind);

            timeProvider.Advance(TimeSpan.FromMinutes(1));
            status.WriteUpdateTo(dto);
            Assert.Equal(initial.AddMinutes(1).UtcDateTime, dto.UpdatedTimestamp);
            Assert.Equal(DateTimeKind.Utc, dto.UpdatedTimestamp.Kind);
            Assert.Equal(initial.UtcDateTime, dto.CreatedTimestamp);

            timeProvider.Advance(TimeSpan.FromMinutes(1));
            status.WriteCommonTo(dto);
            Assert.Equal(initial.AddMinutes(2).UtcDateTime, dto.CreatedTimestamp);
            Assert.Equal(initial.AddMinutes(2).UtcDateTime, dto.UpdatedTimestamp);
            Assert.Equal(DateTimeKind.Utc, dto.CreatedTimestamp.Kind);
            Assert.Equal(DateTimeKind.Utc, dto.UpdatedTimestamp.Kind);

            var mapping = status.CreateCommonDtoMapping();
            Assert.Equal(initial.AddMinutes(2).UtcDateTime, mapping[nameof(dto.CreatedTimestamp)]);
            Assert.Equal(initial.AddMinutes(2).UtcDateTime, mapping[nameof(dto.UpdatedTimestamp)]);
        }

        [Fact]
        public void CreatePluginAccount_プラグインごとの情報を設定する_Test()
        {
            var factory = new DatabaseCommonStatusFactory(new TestEnvironmentProvider(), TimeProvider.System);
            var identifiers = new PluginIdentifiers(new PluginId(new Guid("00000000-1111-2222-3333-444444444444")), "test-plugin");
            var versions = new PluginVersions(new Version(1, 2, 3), new Version(), new Version(), Array.Empty<string>());
            var information = new PluginInformation(identifiers, versions, new PluginAuthors(new Author("test"), PluginLicense.Unknown));
            var first = factory.CreatePluginAccount(identifiers, versions);
            var second = factory.CreatePluginAccount(information);
            var otherIdentifiers = new PluginIdentifiers(new PluginId(new Guid("00000000-1111-2222-3333-555555555555")), "other-plugin");
            var otherVersions = new PluginVersions(new Version(4, 5, 6), new Version(), new Version(), Array.Empty<string>());
            var other = factory.CreatePluginAccount(otherIdentifiers, otherVersions);
            var firstDto = new SetupDto();
            var secondDto = new SetupDto();
            var otherDto = new SetupDto();

            first.WriteCommonTo(firstDto);
            second.WriteCommonTo(secondDto);
            other.WriteCommonTo(otherDto);

            Assert.NotSame(first, second);
            Assert.Equal("other-plugin", otherDto.CreatedProgramName);
            Assert.Equal(new Version(4, 5, 6), otherDto.CreatedProgramVersion);
            Assert.Equal("test-user", firstDto.CreatedAccount);
            Assert.Equal("test-plugin", firstDto.CreatedProgramName);
            Assert.Equal(new Version(1, 2, 3), firstDto.CreatedProgramVersion);
            Assert.Equal(firstDto.CreatedAccount, secondDto.UpdatedAccount);
            Assert.Equal(firstDto.CreatedProgramName, secondDto.UpdatedProgramName);
            Assert.Equal(firstDto.CreatedProgramVersion, secondDto.UpdatedProgramVersion);
            Assert.Equal(secondDto.CreatedTimestamp, secondDto.UpdatedTimestamp);
        }
    }
}
