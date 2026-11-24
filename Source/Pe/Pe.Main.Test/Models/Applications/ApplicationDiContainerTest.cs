using System;
using ContentTypeTextNet.Pe.Library.Database;
using ContentTypeTextNet.Pe.Library.DependencyInjection;
using ContentTypeTextNet.Pe.Main.Models.Applications;
using ContentTypeTextNet.Pe.Main.Models.Data;
using ContentTypeTextNet.Pe.Main.Models.Database;
using ContentTypeTextNet.Pe.Main.Models.Platform;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Xunit;

namespace ContentTypeTextNet.Pe.Main.Test.Models.Applications
{
    public class ApplicationDiContainerTest
    {
        public sealed class CacheConsumer(EnvironmentPathExecuteFileCache cache)
        {
            public EnvironmentPathExecuteFileCache Cache { get; } = cache;
        }

        private sealed class CountingTimeProvider: TimeProvider
        {
            public int TimestampCount { get; private set; }

            public override long GetTimestamp() => ++TimestampCount;
        }

        [Fact]
        public void EnvironmentPathExecuteFileCache_スコープと利用者で共有する_Test()
        {
            var timeProvider = new FakeTimeProvider();
            using var container = Test.CreateDiContainer(NullLoggerFactory.Instance, timeProvider);
            using var scope = container.Scope();

            var expected = container.Build<EnvironmentPathExecuteFileCache>();
            var rootConsumer = container.Build<CacheConsumer>();
            var scopedConsumer = scope.Build<CacheConsumer>();

            Assert.Same(timeProvider, container.Build<System.TimeProvider>());
            Assert.Same(expected, container.Build<EnvironmentPathExecuteFileCache>());
            Assert.Same(expected, scope.Build<EnvironmentPathExecuteFileCache>());
            Assert.Same(expected, rootConsumer.Cache);
            Assert.Same(expected, scopedConsumer.Cache);
        }

        [Fact]
        public void EnvironmentPathExecuteFileCache_別のコンテナでは共有しない_Test()
        {
            using var first = Test.CreateDiContainer(NullLoggerFactory.Instance);
            using var second = Test.CreateDiContainer(NullLoggerFactory.Instance);

            Assert.NotSame(first.Build<EnvironmentPathExecuteFileCache>(), second.Build<EnvironmentPathExecuteFileCache>());
        }

        [Fact]
        public void RegisterDatabase_登録済み時計を全アクセサーに渡す_Test()
        {
            var timeProvider = new CountingTimeProvider();
            using var container = Test.CreateDiContainer(NullLoggerFactory.Instance, timeProvider);
            var databaseFactory = new ApplicationDatabaseFactoryPack(
                new ApplicationDatabaseFactory(true, false),
                new ApplicationDatabaseFactory(true, false),
                new ApplicationDatabaseFactory(true, false)
            );
            var waitTime = new DelayWriterWaitTimePack(TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3));
            container.RegisterDatabase(databaseFactory, waitTime, NullLoggerFactory.Instance);
            var accessors = container.Build<IDatabaseAccessorPack>();

            foreach(var accessor in accessors.Items) {
                var previousCount = timeProvider.TimestampCount;
                Assert.Equal(3, accessor.GetScalar<long>("select 1 + 2"));
                Assert.True(timeProvider.TimestampCount >= previousCount + 2);
            }
        }

        [Fact]
        public void RegisterDatabase_登録済みファクトリを読み書き両方に使う_Test()
        {
            using var container = Test.CreateDiContainer(NullLoggerFactory.Instance);
            var statusFactory = Substitute.For<IDatabaseCommonStatusFactory>();
            var readStatus = Substitute.For<IDatabaseCommonStatus>();
            var writeStatus = Substitute.For<IDatabaseCommonStatus>();
            statusFactory.CreateCurrentAccount().Returns(readStatus, writeStatus);
            container.Unregister<IDatabaseCommonStatusFactory>();
            container.Register<IDatabaseCommonStatusFactory>(statusFactory);
            var databaseFactory = new ApplicationDatabaseFactoryPack(
                new ApplicationDatabaseFactory(true, false),
                new ApplicationDatabaseFactory(true, false),
                new ApplicationDatabaseFactory(true, false)
            );
            var waitTime = new DelayWriterWaitTimePack(TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3));
            container.RegisterDatabase(databaseFactory, waitTime, NullLoggerFactory.Instance);
            var barriers = container.Build<IDatabaseBarrierPack>();

            using(var read = barriers.WaitRead()) {
                Assert.Same(readStatus, read.CommonStatus);
            }
            using(var write = barriers.WaitWrite()) {
                Assert.Same(writeStatus, write.CommonStatus);
            }
            statusFactory.Received(2).CreateCurrentAccount();
        }
    }
}
