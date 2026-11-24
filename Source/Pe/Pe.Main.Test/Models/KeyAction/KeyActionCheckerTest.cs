using System;
using System.Linq;
using System.Windows.Input;
using ContentTypeTextNet.Pe.Bridge.Models.Data;
using ContentTypeTextNet.Pe.Main.Models.Data;
using ContentTypeTextNet.Pe.Main.Models.KeyAction;
using ContentTypeTextNet.Pe.Main.Models.Logic;
using ContentTypeTextNet.Pe.PInvoke.Windows;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace ContentTypeTextNet.Pe.Main.Test.Models.KeyAction
{
    public class KeyActionCheckerTest
    {
        #region property

        private Test Test { get; } = Test.Create();

        #endregion

        #region function

        [Fact]
        public void FindTest_Simple()
        {
            var timeProvider = new FakeTimeProvider();
            var keyActionChecker = new KeyActionChecker(timeProvider, Test.LoggerFactory) {
                KeyDisableToEnableTime = TimeSpan.Zero,
            };
            keyActionChecker.DisableJobs.Add(new KeyActionDisableJob(
                new KeyActionDisableData(KeyActionId.NewId(), false),
                new KeyMappingData() {
                    Key = Key.B
                },
                timeProvider
            ));

            var modifierKeyStatus = new ModifierKeyStatus();

            var expectedUpA = keyActionChecker.Find(false, Key.A, modifierKeyStatus, new KBDLLHOOKSTRUCT());
            var expectedUpB = keyActionChecker.Find(false, Key.B, modifierKeyStatus, new KBDLLHOOKSTRUCT());
            var expectedUpC = keyActionChecker.Find(false, Key.C, modifierKeyStatus, new KBDLLHOOKSTRUCT());
            Assert.Empty(expectedUpA);
            Assert.Empty(expectedUpB);
            Assert.Empty(expectedUpC);

            var expectedDownA = keyActionChecker.Find(true, Key.A, modifierKeyStatus, new KBDLLHOOKSTRUCT());
            var expectedDownB = keyActionChecker.Find(true, Key.B, modifierKeyStatus, new KBDLLHOOKSTRUCT());
            var expectedDownC = keyActionChecker.Find(true, Key.C, modifierKeyStatus, new KBDLLHOOKSTRUCT());
            Assert.Empty(expectedDownA);
            Assert.NotEmpty(expectedDownB);
            Assert.Empty(expectedDownC);

        }

        [Fact]
        public void FindTest_DisableToEnable()
        {
            var timeProvider = new FakeTimeProvider();
            var keyActionChecker = new KeyActionChecker(timeProvider, Test.LoggerFactory);
            keyActionChecker.DisableJobs.Add(new KeyActionDisableJob(
                new KeyActionDisableData(KeyActionId.NewId(), false),
                new KeyMappingData() {
                    Key = Key.A
                },
                timeProvider
            ));

            var modifierKeyStatus = new ModifierKeyStatus();

            var expected1 = keyActionChecker.Find(true, Key.A, modifierKeyStatus, new KBDLLHOOKSTRUCT());
            keyActionChecker.KeyDisableToEnableTime = TimeSpan.MaxValue;
            var expected2 = keyActionChecker.Find(true, Key.A, modifierKeyStatus, new KBDLLHOOKSTRUCT());
            keyActionChecker.KeyDisableToEnableTime = TimeSpan.Zero;
            timeProvider.Advance(TimeSpan.FromTicks(1));
            var expected3 = keyActionChecker.Find(true, Key.A, modifierKeyStatus, new KBDLLHOOKSTRUCT());
            Assert.NotEmpty(expected1);
            Assert.Empty(expected2);
            Assert.NotEmpty(expected3);
        }

        [Fact]
        public void Find_無効化の時刻と境界は注入時計に従う_Test()
        {
            var initial = new DateTimeOffset(2024, 5, 6, 7, 8, 9, TimeSpan.Zero);
            var timeProvider = new FakeTimeProvider(initial);
            var checker = new KeyActionChecker(timeProvider, Test.LoggerFactory) {
                KeyDisableToEnableTime = TimeSpan.FromSeconds(1),
            };
            var job = new KeyActionDisableJob(new KeyActionDisableData(KeyActionId.NewId(), false), new KeyMappingData() { Key = Key.A }, timeProvider);
            checker.DisableJobs.Add(job);
            var modifiers = new ModifierKeyStatus();
            var hook = new KBDLLHOOKSTRUCT();

            Assert.Same(job, Assert.Single(checker.Find(true, Key.A, modifiers, hook)));
            Assert.Equal(initial.UtcDateTime, job.LastCheckTimestamp);
            Assert.Equal(DateTimeKind.Utc, job.LastCheckTimestamp.Kind);
            timeProvider.Advance(TimeSpan.FromSeconds(1));
            Assert.Empty(checker.Find(true, Key.A, modifiers, hook));
            timeProvider.Advance(TimeSpan.FromTicks(1));
            Assert.Same(job, Assert.Single(checker.Find(true, Key.A, modifiers, hook)));
            Assert.Equal(initial.AddSeconds(1).AddTicks(1).UtcDateTime, job.LastCheckTimestamp);
        }

        [Fact]
        public void FindTest_DisableStopEnable()
        {
            var timeProvider = new FakeTimeProvider();
            var keyActionChecker = new KeyActionChecker(timeProvider, Test.LoggerFactory);
            keyActionChecker.DisableJobs.Add(new KeyActionDisableJob(
                new KeyActionDisableData(KeyActionId.NewId(), true),
                new KeyMappingData() {
                    Key = Key.A
                },
                timeProvider
            ));

            var modifierKeyStatus = new ModifierKeyStatus();

            var expected1 = keyActionChecker.Find(true, Key.A, modifierKeyStatus, new KBDLLHOOKSTRUCT());
            keyActionChecker.KeyDisableToEnableTime = TimeSpan.MaxValue;
            var expected2 = keyActionChecker.Find(true, Key.A, modifierKeyStatus, new KBDLLHOOKSTRUCT());
            keyActionChecker.KeyDisableToEnableTime = TimeSpan.Zero;
            var expected3 = keyActionChecker.Find(true, Key.A, modifierKeyStatus, new KBDLLHOOKSTRUCT());
            Assert.NotEmpty(expected1);
            Assert.NotEmpty(expected2);
            Assert.NotEmpty(expected3);
        }

        [Fact]
        [System.Diagnostics.CodeAnalysis.SuppressMessage("Assertions", "xUnit2013:Do not use equality check to check for collection size.", Justification = "<保留中>")]
        public void FindTest_Replace()
        {
            var timeProvider = new FakeTimeProvider();
            var keyActionChecker = new KeyActionChecker(timeProvider, Test.LoggerFactory);
            keyActionChecker.ReplaceJobs.Add(new KeyActionReplaceJob(
                new KeyActionReplaceData(KeyActionId.NewId(), Key.B),
                new KeyMappingData() {
                    Key = Key.A
                }
            ));
            keyActionChecker.DisableJobs.Add(new KeyActionDisableJob(
                new KeyActionDisableData(KeyActionId.NewId(), false),
                new KeyMappingData() {
                    Key = Key.C
                },
                timeProvider
            ));
            keyActionChecker.DisableJobs.Add(new KeyActionDisableJob(
                new KeyActionDisableData(KeyActionId.NewId(), false),
                new KeyMappingData() {
                    Key = Key.C
                },
                timeProvider
            ));

            var modifierKeyStatus = new ModifierKeyStatus();

            var expected1 = keyActionChecker.Find(true, Key.C, modifierKeyStatus, new KBDLLHOOKSTRUCT());
            Assert.Equal(1, expected1.Count);

            var expected2 = keyActionChecker.Find(true, Key.A, modifierKeyStatus, new KBDLLHOOKSTRUCT());
            Assert.Equal(1, expected2.Count);

            keyActionChecker.DisableJobs.Add(new KeyActionDisableJob(
                new KeyActionDisableData(KeyActionId.NewId(), false),
                new KeyMappingData() {
                    Key = Key.A
                },
                timeProvider
            ));
            var expected3 = keyActionChecker.Find(true, Key.A, modifierKeyStatus, new KBDLLHOOKSTRUCT());
            Assert.Equal(1, expected3.Count);
            var job = (KeyActionReplaceJob)expected3.First();
            Assert.Equal(Key.B, keyActionChecker.ReplaceJobs[0].ActionData.ReplaceKey);
        }
        #endregion
    }
}
