using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using ContentTypeTextNet.Pe.Bridge.Models.Data;
using ContentTypeTextNet.Pe.Bridge.Plugin;
using ContentTypeTextNet.Pe.Core.Models.Serialization;
using ContentTypeTextNet.Pe.Library.Common;
using ContentTypeTextNet.Pe.Library.Database;
using ContentTypeTextNet.Pe.Library.Database.Implementations;
using ContentTypeTextNet.Pe.Main.Models.Applications;
using ContentTypeTextNet.Pe.Main.Models.Data;
using ContentTypeTextNet.Pe.Main.Models.Database;
using ContentTypeTextNet.Pe.Main.Models.Database.Dao.Entity;
using Microsoft.Extensions.Logging;

namespace ContentTypeTextNet.Pe.Main.Models.Plugin
{
    public abstract class PluginFileStorageBase
    {
        protected PluginFileStorageBase(DirectoryInfo directoryInfo)
        {
            DirectoryInfo = directoryInfo;
        }

        #region property

        protected DirectoryInfo DirectoryInfo { get; }

        #endregion

        #region function

        protected string AdjustFileName(string name)
        {
            ArgumentNullException.ThrowIfNull(name);

            if(string.IsNullOrWhiteSpace(name)) {
                throw new ArgumentException(null, nameof(name));
            }

            var s = name.Trim();
            var cs = Path.GetInvalidFileNameChars();
            if(s.Any(i => cs.Any(cc => cc == i))) {
                throw new ArgumentException(null, nameof(name));
            }

            return s;
        }

        protected string CombinePath(string directoryName, string fileName)
        {
            var path = string.IsNullOrEmpty(directoryName)
                ? Path.Combine(DirectoryInfo.FullName, fileName)
                : Path.Combine(DirectoryInfo.FullName, directoryName, fileName)
            ;
            return path;
        }

        protected bool Exists(string directoryName, string fileName)
        {
            Debug.Assert(directoryName != null);

            var tunedFileName = AdjustFileName(fileName);
            var path = CombinePath(directoryName, tunedFileName);

            return File.Exists(path);
        }

        protected void Rename(string directoryName, string sourceName, string destinationName, bool overwrite)
        {
            Debug.Assert(directoryName != null);

            if(sourceName == destinationName) {
                throw new ArgumentException($"{nameof(sourceName)} == {nameof(destinationName)}");
            }

            var tunedSourceFileName = AdjustFileName(sourceName);
            var tunedDestinationFileName = AdjustFileName(destinationName);

            var tunedSourceFilePath = CombinePath(directoryName, tunedSourceFileName);
            var tunedDestinationFilePath = CombinePath(directoryName, tunedDestinationFileName);

            File.Move(tunedSourceFilePath, tunedDestinationFilePath, overwrite);
        }

        protected void Copy(string directoryName, string sourceName, string destinationName, bool overwrite)
        {
            Debug.Assert(directoryName != null);

            if(sourceName == destinationName) {
                throw new ArgumentException($"{nameof(sourceName)} == {nameof(destinationName)}");
            }

            var tunedSourceFileName = AdjustFileName(sourceName);
            var tunedDestinationFileName = AdjustFileName(destinationName);

            var tunedSourceFilePath = CombinePath(directoryName, tunedSourceFileName);
            var tunedDestinationFilePath = CombinePath(directoryName, tunedDestinationFileName);

            File.Copy(tunedSourceFilePath, tunedDestinationFilePath, overwrite);
        }

        protected void Delete(string directoryName, string name)
        {
            Debug.Assert(directoryName != null);

            var tunedFileName = AdjustFileName(name);
            var path = CombinePath(directoryName, tunedFileName);
            File.Delete(path);
        }

        protected Stream Open(string directoryName, string name, FileMode fileMode)
        {
            Debug.Assert(directoryName != null);

            var tunedFileName = AdjustFileName(name);
            var path = CombinePath(directoryName, tunedFileName);
            IOUtility.MakeFileParentDirectory(path);
            var stream = new FileStream(path, fileMode, FileAccess.ReadWrite, FileShare.Read);
            return stream;
        }

        #endregion
    }

    /// <inheritdoc cref="IPluginFileStorage"/>
    public class PluginFileStorage: PluginFileStorageBase, IPluginFileStorage
    {
        public PluginFileStorage(DirectoryInfo directoryInfo)
            : base(directoryInfo)
        { }

        #region property
        #endregion

        #region function
        #endregion

        #region IPluginFileStorage

        /// <inheritdoc cref="IPluginFileStorage.Exists(string)"/>
        public bool Exists(string name)
        {
            return Exists(string.Empty, name);
        }

        /// <inheritdoc cref="IPluginFileStorage.Rename(string, string, bool)"/>
        public void Rename(string sourceName, string destinationName, bool overwrite)
        {
            Rename(string.Empty, sourceName, destinationName, overwrite);
        }

        /// <inheritdoc cref="IPluginFileStorage.Copy(string, string, bool)"/>
        public void Copy(string sourceName, string destinationName, bool overwrite)
        {
            Copy(string.Empty, sourceName, destinationName, overwrite);
        }

        /// <inheritdoc cref="IPluginFileStorage.Delete(string)"/>
        public void Delete(string name)
        {
            Delete(string.Empty, name);
        }

        /// <inheritdoc cref="IPluginFileStorage.Open(string, FileMode)"/>
        public Stream Open(string name, FileMode fileMode)
        {
            return Open(string.Empty, name, fileMode);
        }

        #endregion
    }

    public enum PluginPersistenceMode
    {
        /// <summary>
        /// 上流に影響される読み書き。
        /// </summary>
        /// <remarks>
        /// <para>書き込みは状況により不可。</para>
        /// </remarks>
        Context,
        /// <summary>
        /// 単独実施する読み書き。
        /// </summary>
        /// <remarks>
        /// <para>書き込みは状況により不可。</para>
        /// </remarks>
        Barrier,
        /// <summary>
        /// 遅延書き込み。
        /// </summary>
        DelayWriter,
    }

    public abstract class PluginPersistenceStorageBase: IPluginId
    {
        #region define

        protected class DatabaseParameter
        {
            public DatabaseParameter(IDatabaseStatementLoader databaseStatementLoader, IDatabaseContext databaseContext, ILoggerFactory loggerFactory)
            {
                DatabaseStatementLoader = databaseStatementLoader;
                DatabaseContext = databaseContext;
                LoggerFactory = loggerFactory;
            }

            #region property

            /// <inheritdoc cref="ILoggerFactory"/>
            public ILoggerFactory LoggerFactory { get; }
            public IDatabaseStatementLoader DatabaseStatementLoader { get; }
            public IDatabaseContext DatabaseContext { get; }

            #endregion
        }

        #endregion

        /// <summary>
        /// プラグイン用DB操作処理構築。
        /// </summary>
        /// <remarks>
        /// <para>読み込み専用・書き込み可能に分かれる。書き込み専用は基本的に設定画面くらい。</para>
        /// </remarks>
        /// <param name="pluginIdentifiers"></param>
        /// <param name="pluginVersions"></param>
        /// <param name="databaseContext"></param>
        /// <param name="databaseStatementLoader"></param>
        /// <param name="isReadOnly">読み込み専用か。</param>
        /// <param name="databaseCommonStatusFactory"></param>
        /// <param name="loggerFactory"></param>
        protected PluginPersistenceStorageBase(IPluginIdentifiers pluginIdentifiers, IPluginVersions pluginVersions, IDatabaseContext databaseContext, IDatabaseStatementLoader databaseStatementLoader, bool isReadOnly, IDatabaseCommonStatusFactory databaseCommonStatusFactory, ILoggerFactory loggerFactory)
        {
            LoggerFactory = loggerFactory;
            Logger = LoggerFactory.CreateLogger(GetType());
            PluginIdentifiers = pluginIdentifiers;
            PluginVersions = pluginVersions;
            DatabaseContext = databaseContext;
            DatabaseImplementation = databaseContext.Implementation;
            IsReadOnly = isReadOnly;
            DatabaseStatementLoader = databaseStatementLoader;
            DatabaseCommonStatusFactory = databaseCommonStatusFactory;
            Mode = PluginPersistenceMode.Context;
        }

        /// <summary>
        /// プラグイン用DB操作処理構築。
        /// </summary>
        /// <remarks>
        /// <para>読み込み専用・書き込み可能に分かれる。逐次処理される。</para>
        /// </remarks>
        /// <param name="pluginIdentifiers"></param>
        /// <param name="pluginVersions"></param>
        /// <param name="databaseBarrier"></param>
        /// <param name="databaseStatementLoader"></param>
        /// <param name="isReadOnly">読み込み専用か。</param>
        /// <param name="databaseCommonStatusFactory"></param>
        /// <param name="loggerFactory"></param>
        protected PluginPersistenceStorageBase(IPluginIdentifiers pluginIdentifiers, IPluginVersions pluginVersions, IDatabaseBarrier databaseBarrier, IDatabaseStatementLoader databaseStatementLoader, bool isReadOnly, IDatabaseCommonStatusFactory databaseCommonStatusFactory, ILoggerFactory loggerFactory)
        {
            LoggerFactory = loggerFactory;
            Logger = LoggerFactory.CreateLogger(GetType());
            PluginIdentifiers = pluginIdentifiers;
            PluginVersions = pluginVersions;
            DatabaseBarrier = databaseBarrier;
            IsReadOnly = isReadOnly;
            DatabaseStatementLoader = databaseStatementLoader;
            DatabaseCommonStatusFactory = databaseCommonStatusFactory;
            Mode = PluginPersistenceMode.Barrier;
        }

        /// <summary>
        /// プラグイン用DB操作処理構築。
        /// </summary>
        /// <remarks>
        /// <para>通常実行時の書き込み処理で、遅延処理される。</para>
        /// </remarks>
        /// <param name="pluginIdentifiers"></param>
        /// <param name="pluginVersions"></param>
        /// <param name="databaseBarrier"></param>
        /// <param name="databaseDelayWriter"></param>
        /// <param name="databaseStatementLoader"></param>
        /// <param name="databaseCommonStatusFactory"></param>
        /// <param name="loggerFactory"></param>
        protected PluginPersistenceStorageBase(IPluginIdentifiers pluginIdentifiers, IPluginVersions pluginVersions, IDatabaseBarrier databaseBarrier, IDatabaseDelayWriter databaseDelayWriter, IDatabaseStatementLoader databaseStatementLoader, IDatabaseCommonStatusFactory databaseCommonStatusFactory, ILoggerFactory loggerFactory)
        {
            LoggerFactory = loggerFactory;
            Logger = LoggerFactory.CreateLogger(GetType());
            PluginIdentifiers = pluginIdentifiers;
            PluginVersions = pluginVersions;
            DatabaseBarrier = databaseBarrier;
            DatabaseDelayWriter = databaseDelayWriter;
            DatabaseStatementLoader = databaseStatementLoader;
            DatabaseCommonStatusFactory = databaseCommonStatusFactory;
            IsReadOnly = false;
            Mode = PluginPersistenceMode.DelayWriter;
        }

        #region property

        /// <inheritdoc cref="ILoggerFactory"/>
        protected ILoggerFactory LoggerFactory { get; }
        /// <inheritdoc cref="ILogger"/>
        protected ILogger Logger { get; }

        protected IPluginIdentifiers PluginIdentifiers { get; }
        public string PluginName => PluginIdentifiers.PluginName;
        protected IPluginVersions PluginVersions { get; }

        protected PluginPersistenceMode Mode { get; }
        protected IDatabaseImplementation? DatabaseImplementation { get; }
        protected IDatabaseContext? DatabaseContext { get; }
        protected IDatabaseBarrier? DatabaseBarrier { get; }
        protected IDatabaseDelayWriter? DatabaseDelayWriter { get; }
        protected IDatabaseStatementLoader DatabaseStatementLoader { get; }
        protected IDatabaseCommonStatusFactory DatabaseCommonStatusFactory { get; }

        public bool IsReadOnly { get; }

        #endregion

        #region function

        protected string NormalizeKey(string key)
        {
            return string.IsNullOrWhiteSpace(key)
                ? string.Empty
                : key.Trim()
            ;
        }

        protected IEnumerable<string> GetKeysCore(Func<DatabaseParameter, IEnumerable<string>> func)
        {
            switch(Mode) {
                case PluginPersistenceMode.Context: {
                        Debug.Assert(DatabaseContext != null);
                        Debug.Assert(DatabaseImplementation != null);

                        return func(new DatabaseParameter(DatabaseStatementLoader, DatabaseContext, LoggerFactory));
                    }

                case PluginPersistenceMode.Barrier:
                case PluginPersistenceMode.DelayWriter: {
                        Debug.Assert(DatabaseBarrier != null);

                        if(Mode == PluginPersistenceMode.DelayWriter) {
                            Debug.Assert(DatabaseDelayWriter != null);
                            DatabaseDelayWriter.Flush();
                        }

                        return DatabaseBarrier.ReadData(c => {
                            return func(new DatabaseParameter(DatabaseStatementLoader, c, LoggerFactory));
                        });
                    }

                default:
                    throw new NotImplementedException();
            }
        }

        protected bool ExistsCore<TParameter>(TParameter parameter, Func<TParameter, DatabaseParameter, bool> func)
        {
            switch(Mode) {
                case PluginPersistenceMode.Context: {
                        Debug.Assert(DatabaseContext != null);
                        Debug.Assert(DatabaseImplementation != null);

                        return func(parameter, new DatabaseParameter(DatabaseStatementLoader, DatabaseContext, LoggerFactory));
                    }

                case PluginPersistenceMode.Barrier:
                case PluginPersistenceMode.DelayWriter: {
                        Debug.Assert(DatabaseBarrier != null);

                        if(Mode == PluginPersistenceMode.DelayWriter) {
                            Debug.Assert(DatabaseDelayWriter != null);
                            DatabaseDelayWriter.Flush();
                        }

                        return DatabaseBarrier.ReadData(c => {
                            return func(parameter, new DatabaseParameter(DatabaseStatementLoader, c, LoggerFactory));
                        });
                    }

                default:
                    throw new NotImplementedException();
            }
        }

        protected bool TryGetCore<TValue, TParameter>(TParameter parameter, Func<TParameter, DatabaseParameter, PluginSettingRawValue?> func, [MaybeNullWhen(returnValue: false)] out TValue value)
        {
            if(Mode == PluginPersistenceMode.DelayWriter) {
                // 遅延書き込み待機を終了
                Debug.Assert(DatabaseDelayWriter != null);
                DatabaseDelayWriter.Flush();
            }

            PluginSettingRawValue? data;
            switch(Mode) {
                case PluginPersistenceMode.Context: {
                        Debug.Assert(DatabaseContext != null);
                        Debug.Assert(DatabaseImplementation != null);

                        data = func(parameter, new DatabaseParameter(DatabaseStatementLoader, DatabaseContext, LoggerFactory));
                    }
                    break;

                case PluginPersistenceMode.Barrier:
                case PluginPersistenceMode.DelayWriter: {
                        Debug.Assert(DatabaseBarrier != null);

                        if(Mode == PluginPersistenceMode.DelayWriter) {
                            Debug.Assert(DatabaseDelayWriter != null);
                            DatabaseDelayWriter.Flush();
                        }

                        data = DatabaseBarrier.ReadData(c => {
                            return func(parameter, new DatabaseParameter(DatabaseStatementLoader, c, LoggerFactory));
                        });
                    }
                    break;

                default:
                    throw new NotImplementedException();
            }

            if(data == null) {
                value = default;
                return false;
            }

            switch(data.Format) {
                case PluginPersistenceFormat.SimpleXml:
                case PluginPersistenceFormat.DataXml: {
                        SerializerBase serializer = data.Format switch {
                            PluginPersistenceFormat.SimpleXml => new XmlSerializer(),
                            PluginPersistenceFormat.DataXml => new XmlDataContractSerializer(),
                            _ => throw new NotImplementedException(),
                        };
                        try {
                            var binary = Encoding.UTF8.GetBytes(data.Value);
                            using(var stream = new MemoryReleaseStream(binary)) {
                                value = serializer.Load<TValue>(stream);
                                return true;
                            }
                        } catch(Exception ex) {
                            Logger.LogError(ex, "{Message}", ex.Message);
                            value = default;
                            return false;
                        }
                    }

                case PluginPersistenceFormat.Json: {
                        try {
                            value = JsonSerializer.Deserialize<TValue>(data.Value)!;
                            return true;
                        } catch(Exception ex) {
                            Logger.LogError(ex, "{Message}", ex.Message);
                            value = default;
                            return false;
                        }
                    }

                case PluginPersistenceFormat.Text: {
                        if(typeof(TValue) != typeof(string)) {
                            Logger.LogWarning("文字列であるべきデータ: value -> {TValue}", typeof(TValue));
                            value = default;
                            return false;
                        }

                        value = (TValue)(object)data.Value;
                        return true;
                    }

                default:
                    throw new NotImplementedException();
            }
        }

        protected bool SetCore<TValue, TParameter>(TValue value, PluginPersistenceFormat format, TParameter parameter, Action<TParameter, DatabaseParameter, PluginSettingRawValue> action)
            where TValue : notnull
        {
            if(IsReadOnly) {
                throw new InvalidOperationException(nameof(IsReadOnly));
            }

            string textValue;

            switch(format) {
                case PluginPersistenceFormat.SimpleXml:
                case PluginPersistenceFormat.DataXml: {
                        SerializerBase serializer = format switch {
                            PluginPersistenceFormat.SimpleXml => new XmlSerializer(),
                            PluginPersistenceFormat.DataXml => new XmlDataContractSerializer(),
                            _ => throw new NotImplementedException(),
                        };
                        try {
                            using(var stream = new MemoryReleaseStream()) {
                                serializer.Save(value, stream);
                                textValue = serializer.Encoding.GetString(stream.GetBuffer(), 0, (int)stream.Length);
                            }
                        } catch(Exception ex) {
                            Logger.LogError(ex, "{Message}", ex.Message);
                            return false;
                        }
                    }
                    break;

                case PluginPersistenceFormat.Json: {
                        try {
                            textValue = JsonSerializer.Serialize(value);
                        } catch(Exception ex) {
                            Logger.LogError(ex, "{Message}", ex.Message);
                            return false;
                        }
                    }
                    break;

                case PluginPersistenceFormat.Text: {
                        if(typeof(TValue) != typeof(string)) {
                            Logger.LogWarning("文字列であるべきデータ: {Value} -> {TValue}", nameof(value), typeof(TValue));
                            textValue = value.ToString()! ?? string.Empty;
                        } else {
                            textValue = (string)(object)value;
                        }
                    }
                    break;

                default:
                    throw new NotImplementedException();
            }

            var data = new PluginSettingRawValue(format, textValue);

            switch(Mode) {
                case PluginPersistenceMode.Context: {
                        Debug.Assert(DatabaseContext != null);
                        Debug.Assert(DatabaseImplementation != null);

                        action(parameter, new DatabaseParameter(DatabaseStatementLoader, DatabaseContext, LoggerFactory), data);
                    }
                    break;

                case PluginPersistenceMode.Barrier: {
                        Debug.Assert(DatabaseBarrier != null);

                        using(var context = DatabaseBarrier.WaitWrite()) {
                            action(parameter, new DatabaseParameter(DatabaseStatementLoader, context, LoggerFactory), data);
                            context.Commit();
                        }
                    }
                    break;

                case PluginPersistenceMode.DelayWriter: {
                        Debug.Assert(DatabaseDelayWriter != null);

                        DatabaseDelayWriter.Stock(c => {
                            action(parameter, new DatabaseParameter(DatabaseStatementLoader, c, LoggerFactory), data);
                        });
                    }
                    break;

                default:
                    throw new NotImplementedException();
            }

            return true;
        }

        protected bool DeleteCore<TParameter>(TParameter parameter, Func<TParameter, DatabaseParameter, bool> func)
        {
            if(IsReadOnly) {
                throw new InvalidOperationException(nameof(IsReadOnly));
            }

            if(Mode == PluginPersistenceMode.DelayWriter) {
                // 遅延書き込み待機を終了
                Debug.Assert(DatabaseDelayWriter != null);
                DatabaseDelayWriter.Flush();
            }

            switch(Mode) {
                case PluginPersistenceMode.Context: {
                        Debug.Assert(DatabaseContext != null);
                        Debug.Assert(DatabaseImplementation != null);

                        return func(parameter, new DatabaseParameter(DatabaseStatementLoader, DatabaseContext, LoggerFactory));
                    }

                case PluginPersistenceMode.Barrier: {
                        Debug.Assert(DatabaseBarrier != null);

                        using(var context = DatabaseBarrier.WaitWrite()) {
                            var result = func(parameter, new DatabaseParameter(DatabaseStatementLoader, context, LoggerFactory));
                            context.Commit();
                            return result;
                        }
                    }

                case PluginPersistenceMode.DelayWriter: {
                        Debug.Assert(DatabaseDelayWriter != null);

                        DatabaseDelayWriter.Stock(c => {
                            var result = func(parameter, new DatabaseParameter(DatabaseStatementLoader, c, LoggerFactory));
                            Logger.LogWarning("result = {Result}", result);
                        });
                        // 成功したかどうか不明
                        return false;
                    }

                default:
                    throw new NotImplementedException();
            }
        }

        #endregion

        #region IPluginId

        public PluginId PluginId => PluginIdentifiers.PluginId;

        #endregion
    }

    /// <inheritdoc cref="IPluginPersistenceStorage"/>
    public sealed class PluginPersistenceStorage: PluginPersistenceStorageBase, IPluginPersistenceStorage
    {
        /// <inheritdoc cref="PluginPersistenceStorageBase.PluginPersistenceStorageBase(IPluginIdentifiers, IPluginVersions, IDatabaseContext, IDatabaseStatementLoader, bool, IDatabaseCommonStatusFactory, ILoggerFactory)"/>
        public PluginPersistenceStorage(IPluginIdentifiers pluginIdentifiers, IPluginVersions pluginVersions, IDatabaseContext databaseContext, IDatabaseStatementLoader databaseStatementLoader, bool isReadOnly, IDatabaseCommonStatusFactory databaseCommonStatusFactory, ILoggerFactory loggerFactory)
            : base(pluginIdentifiers, pluginVersions, databaseContext, databaseStatementLoader, isReadOnly, databaseCommonStatusFactory, loggerFactory)
        { }

        /// <inheritdoc cref="PluginPersistenceStorageBase.PluginPersistenceStorageBase(IPluginIdentifiers, IPluginVersions, IDatabaseBarrier, IDatabaseStatementLoader, bool, IDatabaseCommonStatusFactory, ILoggerFactory)"/>
        public PluginPersistenceStorage(IPluginIdentifiers pluginIdentifiers, IPluginVersions pluginVersions, IDatabaseBarrier databaseBarrier, IDatabaseStatementLoader databaseStatementLoader, bool isReadOnly, IDatabaseCommonStatusFactory databaseCommonStatusFactory, ILoggerFactory loggerFactory)
            : base(pluginIdentifiers, pluginVersions, databaseBarrier, databaseStatementLoader, isReadOnly, databaseCommonStatusFactory, loggerFactory)
        { }

        /// <inheritdoc cref="PluginPersistenceStorageBase.PluginPersistenceStorageBase(IPluginIdentifiers, IPluginVersions, IDatabaseBarrier, IDatabaseDelayWriter, IDatabaseStatementLoader, IDatabaseCommonStatusFactory, ILoggerFactory)"/>
        public PluginPersistenceStorage(IPluginIdentifiers pluginIdentifiers, IPluginVersions pluginVersions, IDatabaseBarrier databaseBarrier, IDatabaseDelayWriter databaseDelayWriter, IDatabaseStatementLoader databaseStatementLoader, IDatabaseCommonStatusFactory databaseCommonStatusFactory, ILoggerFactory loggerFactory)
            : base(pluginIdentifiers, pluginVersions, databaseBarrier, databaseDelayWriter, databaseStatementLoader, databaseCommonStatusFactory, loggerFactory)
        { }

        #region property


        #endregion

        #region function

        #endregion

        #region IPluginPersistenceStorage

        /// <inheritdoc cref="IPluginPersistenceStorage.GetKeys()"/>
        public IEnumerable<string> GetKeys()
        {
            return GetKeysCore((d) => {
                var daoFactory = new AppDaoFactory(d.DatabaseContext, d.DatabaseStatementLoader, d.LoggerFactory);
                var pluginSettingsEntityDao = daoFactory.Create<PluginSettingsEntityDao>();
                return pluginSettingsEntityDao.SelectPluginSettingKeys(PluginId);
            });
        }

        /// <inheritdoc cref="IPluginPersistenceStorage.Exists(string)"/>
        public bool Exists(string key)
        {
            return ExistsCore(key, (p, d) => {
                var daoFactory = new AppDaoFactory(d.DatabaseContext, d.DatabaseStatementLoader, d.LoggerFactory);
                var pluginSettingsEntityDao = daoFactory.Create<PluginSettingsEntityDao>();
                return pluginSettingsEntityDao.SelectExistsPluginSetting(PluginId, NormalizeKey(key));
            });
        }

        /// <inheritdoc cref="IPluginPersistenceStorage.TryGet{TValue}(string, out TValue)"/>
        public bool TryGet<TValue>(string key, [MaybeNullWhen(returnValue: false)] out TValue value)
        {
            return TryGetCore(key, (p, d) => {
                var daoFactory = new AppDaoFactory(d.DatabaseContext, d.DatabaseStatementLoader, d.LoggerFactory);
                var pluginSettingsEntityDao = daoFactory.Create<PluginSettingsEntityDao>();
                return pluginSettingsEntityDao.SelectPluginSettingValue(PluginId, NormalizeKey(key));
            }, out value);
        }

        /// <inheritdoc cref="IPluginPersistenceStorage.Set{TValue}(string, TValue, PluginPersistenceFormat)"/>
        public bool Set<TValue>(string key, TValue value, PluginPersistenceFormat format)
            where TValue : notnull
        {
            return SetCore(value, format, key, (p, d, v) => {
                var daoFactory = new AppDaoFactory(d.DatabaseContext, d.DatabaseStatementLoader, d.LoggerFactory);
                var pluginSettingsEntityDao = daoFactory.Create<PluginSettingsEntityDao>();
                var normalizedKey = NormalizeKey(p);
                if(pluginSettingsEntityDao.SelectExistsPluginSetting(PluginId, normalizedKey)) {
                    pluginSettingsEntityDao.UpdatePluginSetting(PluginId, normalizedKey, v, DatabaseCommonStatusFactory.CreatePluginAccount(PluginIdentifiers, PluginVersions));
                } else {
                    pluginSettingsEntityDao.InsertPluginSetting(PluginId, normalizedKey, v, DatabaseCommonStatusFactory.CreatePluginAccount(PluginIdentifiers, PluginVersions));
                }
            });
        }
        /// <inheritdoc cref="IPluginPersistenceStorage.Set{TValue}(string, TValue)"/>
        public bool Set<TValue>(string key, TValue value)
            where TValue : notnull
        {
            return Set(key, value, PluginPersistenceFormat.Json);
        }

        /// <inheritdoc cref="IPluginPersistenceStorage.Delete(string)"/>
        public bool Delete(string key)
        {
            return DeleteCore(key, (p, d) => {
                var daoFactory = new AppDaoFactory(d.DatabaseContext, d.DatabaseStatementLoader, d.LoggerFactory);
                var pluginSettingsEntityDao = daoFactory.Create<PluginSettingsEntityDao>();
                return pluginSettingsEntityDao.DeletePluginSetting(PluginId, NormalizeKey(key));
            });
        }

        #endregion
    }

    /// <inheritdoc cref="IPluginFiles"/>
    public class PluginFiles: IPluginFiles
    {
        public PluginFiles(PluginFileStorage user, PluginFileStorage machine, PluginFileStorage temporary)
        {
            User = user;
            Machine = machine;
            Temporary = temporary;
        }

        #region IPluginFile

        /// <inheritdoc cref="IPluginFiles.User"/>
        public PluginFileStorage User { get; }
        IPluginFileStorage IPluginFiles.User => User;
        /// <inheritdoc cref="IPluginFiles.Machine"/>
        public PluginFileStorage Machine { get; }
        IPluginFileStorage IPluginFiles.Machine => Machine;
        /// <inheritdoc cref="IPluginFiles.Temporary"/>
        public PluginFileStorage Temporary { get; }
        IPluginFileStorage IPluginFiles.Temporary => Temporary;

        #endregion
    }

    /// <inheritdoc cref="IPluginPersistence"/>
    public class PluginPersistence: IPluginPersistence
    {
        public PluginPersistence(PluginPersistenceStorage normal, PluginPersistenceStorage large, PluginPersistenceStorage temporary)
        {
            Normal = normal;
            Large = large;
            Temporary = temporary;
        }

        #region IPluginPersistence

        /// <inheritdoc cref="IPluginPersistence.Normal"/>
        public PluginPersistenceStorage Normal { get; }
        IPluginPersistenceStorage IPluginPersistence.Normal => Normal;
        /// <inheritdoc cref="IPluginPersistence.Large"/>
        public PluginPersistenceStorage Large { get; }
        IPluginPersistenceStorage IPluginPersistence.Large => Large;
        /// <inheritdoc cref="IPluginPersistence.Temporary"/>
        public PluginPersistenceStorage Temporary { get; }
        IPluginPersistenceStorage IPluginPersistence.Temporary => Temporary;

        #endregion
    }

    /// <inheritdoc cref="IPluginStorage"/>
    public class PluginStorage: IPluginStorage
    {
        public PluginStorage(PluginFiles file, PluginPersistence persistence)
        {
            File = file;
            Persistence = persistence;
        }

        #region IPluginStorage

        /// <inheritdoc cref="IPluginStorage.File"/>
        public PluginFiles File { get; }
        IPluginFiles IPluginStorage.File => File;
        /// <inheritdoc cref="IPluginStorage.Persistence"/>
        public PluginPersistence Persistence { get; }
        IPluginPersistence IPluginStorage.Persistence => Persistence;

        #endregion
    }
}
