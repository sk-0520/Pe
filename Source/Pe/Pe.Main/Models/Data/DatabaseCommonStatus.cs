using System;
using System.Collections.Generic;
using ContentTypeTextNet.Pe.Bridge.Models;

namespace ContentTypeTextNet.Pe.Main.Models.Data
{
    /// <summary>
    /// DB共通カラム状態設定処理。
    /// </summary>
    public interface IDatabaseCommonStatus
    {
        #region function

        /// <summary>
        /// 作成ステータスの書き込み。
        /// </summary>
        /// <param name="dto">書き込み対象。</param>
        void WriteCreateTo(IWritableCreateDto dto);
        /// <summary>
        /// 更新ステータスの書き込み。
        /// </summary>
        /// <param name="dto">書き込み対象。</param>
        void WriteUpdateTo(IWritableUpdateDto dto);
        /// <summary>
        /// 作成・更新ステータスの書き込み。
        /// </summary>
        /// <param name="dto">書き込み対象。</param>
        void WriteCommonTo(IWritableCommonDto dto);
        /// <summary>
        /// 作成・更新ステータス設定済み辞書の生成。
        /// </summary>
        /// <returns>生成辞書。</returns>
        IDictionary<string, object> CreateCommonDtoMapping();

        #endregion
    }

    internal record class DatabaseCommonStatus: IDatabaseCommonStatus
    {
        #region define

        class CommonDtoImpl: CommonDtoBase
        { }

        #endregion

        public DatabaseCommonStatus(TimeProvider timeProvider)
        {
            TimeProvider = timeProvider;
        }

        #region property

        private TimeProvider TimeProvider { get; }

        public required string Account { get; init; }
        public required string ProgramName { get; init; }
        public required Version ProgramVersion { get; init; }

        #endregion

        #region function

        void WriteCreateCore(IWritableCreateDto dto, [DateTimeKind(DateTimeKind.Utc)] DateTime timestamp)
        {
            dto.CreatedAccount = Account;
            dto.CreatedTimestamp = timestamp;
            dto.CreatedProgramName = ProgramName;
            dto.CreatedProgramVersion = ProgramVersion;
        }

        void WriteUpdateCore(IWritableUpdateDto dto, [DateTimeKind(DateTimeKind.Utc)] DateTime timestamp)
        {
            dto.UpdatedAccount = Account;
            dto.UpdatedTimestamp = timestamp;
            dto.UpdatedProgramName = ProgramName;
            dto.UpdatedProgramVersion = ProgramVersion;
        }


        #endregion

        #region IDatabaseCommonStatus

        public void WriteCreateTo(IWritableCreateDto dto)
        {
            WriteCreateCore(dto, TimeProvider.GetUtcNow().UtcDateTime);
        }

        public void WriteUpdateTo(IWritableUpdateDto dto)
        {
            WriteUpdateCore(dto, TimeProvider.GetUtcNow().UtcDateTime);
        }

        public void WriteCommonTo(IWritableCommonDto dto)
        {
            var timestamp = TimeProvider.GetUtcNow().UtcDateTime;

            WriteCreateCore(dto, timestamp);
            WriteUpdateCore(dto, timestamp);
        }

        public IDictionary<string, object> CreateCommonDtoMapping()
        {
            var result = new Dictionary<string, object>();

            var commonDto = new CommonDtoImpl();
            WriteCommonTo(commonDto);
            foreach(var propertyInfo in commonDto.GetType().GetProperties()) {
                var value = propertyInfo.GetValue(commonDto);
                result.Add(propertyInfo.Name, value!); // null は来んでしょ
            }

            return result;
        }

        #endregion
    }
}
