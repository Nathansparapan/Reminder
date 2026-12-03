using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Serialization;
using Microsoft.Data.Sqlite;

namespace Reminder
{
    internal sealed class TaskStore
    {
        private const int ApplicationId = 0x524D4E44;
        private const int SchemaVersion = 1;
        private const string Columns = "id, title, due_utc, priority, completed_utc";
        private readonly string legacyPath;
        private readonly string initializedPath;
        public string DefaultPath { get; }
        public string DatabasePath { get; private set; }

        public TaskStore(string directory, string selectedPath = null)
        {
            DefaultPath = Path.GetFullPath(Path.Combine(directory, "lembretes.db"));
            legacyPath = Path.Combine(directory, "lembretes.xml");
            initializedPath = Path.Combine(directory, "lembretes.sqlite-inicializado");
            DatabasePath = string.IsNullOrEmpty(selectedPath) ? DefaultPath : NormalizePath(selectedPath);
            if (IsDefault(DatabasePath) && !File.Exists(initializedPath)) PrepareDefault();
        }

        public string NormalizePath(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return DefaultPath;
            string expanded = Environment.ExpandEnvironmentVariables(input.Trim().Trim('"'));
            if (!Path.IsPathFullyQualified(expanded) || expanded.StartsWith(@"\\.\", StringComparison.Ordinal))
                throw new IOException("Informe o caminho completo para o arquivo SQLite.");
            return Path.GetFullPath(expanded);
        }

        private bool IsDefault(string path) => string.Equals(path, DefaultPath, StringComparison.OrdinalIgnoreCase);

        public void SelectDatabase(string input, Action<string> saveSelection)
        {
            string path = NormalizePath(input);
            if (IsDefault(path)) PrepareDefault();
            else
            {
                using var target = Connect(path);
                Validate(target);
                RequireRollbackJournal(target);
                // Acquire and release a write transaction to check access before saving the setting.
                using var probe = target.BeginTransaction();
                Run(target, probe, "UPDATE reminders SET title = title WHERE 0");
            }
            saveSelection(IsDefault(path) ? "" : path);
            DatabasePath = path;
        }

        public IReadOnlyList<TaskItem> Items => Read("ORDER BY due_utc, id");

        public IReadOnlyList<TaskItem> List(bool completed) => Read(completed
            ? "WHERE completed_utc IS NOT NULL ORDER BY completed_utc DESC, id"
            : "WHERE completed_utc IS NULL ORDER BY due_utc, priority DESC, id");

        public int Count(bool completed)
        {
            using var connection = Connect(DatabasePath);
            using var command = connection.CreateCommand();
            command.CommandText = completed
                ? "SELECT COUNT(*) FROM reminders WHERE completed_utc IS NOT NULL"
                : "SELECT COUNT(*) FROM reminders WHERE completed_utc IS NULL";
            return Convert.ToInt32(command.ExecuteScalar());
        }

        public IReadOnlyList<TaskItem> Due(DateTime now, int limit = -1) =>
            Read("WHERE completed_utc IS NULL AND due_utc <= $now ORDER BY priority DESC, due_utc, id LIMIT $limit", now, limit);

        public (TaskItem Item, int Count) NextDue(string path, DateTime now)
        {
            using var connection = Connect(path);
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT " + Columns + """
                , (SELECT COUNT(*) FROM reminders WHERE completed_utc IS NULL AND due_utc <= $now)
                FROM reminders WHERE completed_utc IS NULL AND due_utc <= $now
                ORDER BY priority DESC, due_utc, id LIMIT 1
                """;
            command.Parameters.AddWithValue("$now", now.Ticks);
            using var reader = command.ExecuteReader();
            return reader.Read() ? (ReadItem(reader), reader.GetInt32(5)) : (null, 0);
        }

        private List<TaskItem> Read(string query, DateTime? now = null, int limit = -1)
        {
            using var connection = Connect(DatabasePath);
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT " + Columns + " FROM reminders " + query;
            if (now.HasValue)
            {
                command.Parameters.AddWithValue("$now", now.Value.Ticks);
                command.Parameters.AddWithValue("$limit", limit);
            }
            using var reader = command.ExecuteReader();
            var result = new List<TaskItem>();
            while (reader.Read())
                result.Add(ReadItem(reader));
            return result;
        }

        private static TaskItem ReadItem(SqliteDataReader reader) => new TaskItem
        {
            Id = Guid.Parse(reader.GetString(0)),
            Title = reader.GetString(1),
            DueUtc = new DateTime(reader.GetInt64(2), DateTimeKind.Utc),
            Priority = (Priority)reader.GetInt32(3),
            CompletedUtc = reader.IsDBNull(4) ? null : new DateTime(reader.GetInt64(4), DateTimeKind.Utc)
        };

        public bool IsPending(Guid id)
        {
            using var connection = Connect(DatabasePath);
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT 1 FROM reminders WHERE id = $id AND completed_utc IS NULL";
            command.Parameters.AddWithValue("$id", id.ToString("D"));
            return command.ExecuteScalar() != null;
        }

        public void Put(TaskItem item)
        {
            using var connection = Connect(DatabasePath);
            using var command = UpsertCommand(connection, null);
            Bind(command, item);
            command.ExecuteNonQuery();
        }

        public void Remove(Guid id)
        {
            using var connection = Connect(DatabasePath);
            using var command = connection.CreateCommand();
            command.CommandText = "DELETE FROM reminders WHERE id = $id";
            command.Parameters.AddWithValue("$id", id.ToString("D"));
            command.ExecuteNonQuery();
        }

        private void PrepareDefault()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(DefaultPath));
            bool initialized = File.Exists(initializedPath);
            if (initialized && !File.Exists(DefaultPath))
                throw new FileNotFoundException("O banco local foi movido ou está inacessível. Localize o arquivo ou copie-o de volta ao caminho padrão.");
            using var connection = Connect(DefaultPath, initialized ? SqliteOpenMode.ReadWrite : SqliteOpenMode.ReadWriteCreate);
            using var transaction = connection.BeginTransaction();
            if (Convert.ToInt32(Run(connection, transaction, "PRAGMA application_id")) != ApplicationId)
            {
                if (initialized || Convert.ToInt32(Run(connection, transaction, "PRAGMA application_id")) != 0 ||
                    Convert.ToInt32(Run(connection, transaction, "SELECT COUNT(*) FROM sqlite_schema")) != 0)
                    throw new InvalidDataException("O arquivo selecionado não é um banco do Reminder.");

                Run(connection, transaction, """
                    CREATE TABLE reminders (
                        id TEXT NOT NULL PRIMARY KEY,
                        title TEXT NOT NULL,
                        due_utc INTEGER NOT NULL,
                        priority INTEGER NOT NULL CHECK (priority BETWEEN 0 AND 2),
                        completed_utc INTEGER
                    );
                    CREATE INDEX pending_due ON reminders (due_utc, priority DESC, id) WHERE completed_utc IS NULL;
                    CREATE INDEX completed_date ON reminders (completed_utc DESC, id) WHERE completed_utc IS NOT NULL;
                    """);
                using var insert = UpsertCommand(connection, transaction);
                foreach (var item in ReadLegacy())
                {
                    Bind(insert, item);
                    insert.ExecuteNonQuery();
                }
                Run(connection, transaction, $"PRAGMA application_id = {ApplicationId}; PRAGMA user_version = {SchemaVersion};");
            }
            Validate(connection, transaction);
            transaction.Commit();
            RequireRollbackJournal(connection);
            if (!initialized)
            {
                using var marker = File.Open(initializedPath, FileMode.OpenOrCreate, FileAccess.Write);
            }
        }

        private IEnumerable<TaskItem> ReadLegacy()
        {
            List<TaskItem> items;
            try
            {
                using var stream = File.OpenRead(legacyPath);
                items = (List<TaskItem>)new XmlSerializer(typeof(List<TaskItem>)).Deserialize(stream);
            }
            catch (FileNotFoundException) { return Array.Empty<TaskItem>(); }
            if (items == null || items.Any(item => item == null || item.Id == Guid.Empty ||
                string.IsNullOrWhiteSpace(item.Title) || item.DueUtc.Kind != DateTimeKind.Utc ||
                (item.CompletedUtc.HasValue && item.CompletedUtc.Value.Kind != DateTimeKind.Utc)) ||
                items.Select(item => item.Id).Distinct().Count() != items.Count)
                throw new InvalidDataException("O XML de lembretes contém dados inválidos.");
            return items;
        }

        private static SqliteConnection Connect(string path, SqliteOpenMode mode = SqliteOpenMode.ReadWrite)
        {
            var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = path, Mode = mode, Pooling = false, DefaultTimeout = 1
            }.ToString());
            try { connection.Open(); return connection; }
            catch { connection.Dispose(); throw; }
        }

        private static void Validate(SqliteConnection connection, SqliteTransaction transaction = null)
        {
            if (Convert.ToInt32(Run(connection, transaction, "PRAGMA application_id")) != ApplicationId ||
                Convert.ToInt32(Run(connection, transaction, "PRAGMA user_version")) != SchemaVersion)
                throw new InvalidDataException("Selecione um banco SQLite criado por uma versão compatível do Reminder.");
            Run(connection, transaction, "SELECT " + Columns + " FROM reminders LIMIT 1");
        }

        private static void RequireRollbackJournal(SqliteConnection connection)
        {
            if (!string.Equals(Run(connection, null, "PRAGMA journal_mode = DELETE") as string, "delete", StringComparison.OrdinalIgnoreCase))
                throw new IOException("Não foi possível ativar o modo de gravação do Reminder neste arquivo.");
        }

        private static object Run(SqliteConnection connection, SqliteTransaction transaction, string sql)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = sql;
            return command.ExecuteScalar();
        }

        private static SqliteCommand UpsertCommand(SqliteConnection connection, SqliteTransaction transaction)
        {
            var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                INSERT INTO reminders (id, title, due_utc, priority, completed_utc)
                VALUES ($id, $title, $due, $priority, $completed)
                ON CONFLICT (id) DO UPDATE SET title = excluded.title, due_utc = excluded.due_utc,
                    priority = excluded.priority, completed_utc = excluded.completed_utc;
                """;
            command.Parameters.Add("$id", SqliteType.Text);
            command.Parameters.Add("$title", SqliteType.Text);
            command.Parameters.Add("$due", SqliteType.Integer);
            command.Parameters.Add("$priority", SqliteType.Integer);
            command.Parameters.Add("$completed", SqliteType.Integer);
            return command;
        }

        private static void Bind(SqliteCommand command, TaskItem item)
        {
            command.Parameters["$id"].Value = item.Id.ToString("D");
            command.Parameters["$title"].Value = item.Title;
            command.Parameters["$due"].Value = item.DueUtc.Ticks;
            command.Parameters["$priority"].Value = (int)item.Priority;
            command.Parameters["$completed"].Value = item.CompletedUtc.HasValue ? item.CompletedUtc.Value.Ticks : DBNull.Value;
        }
    }
}

