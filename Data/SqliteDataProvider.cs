using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using Newtonsoft.Json;

// NuGet Package Required: System.Data.SQLite.Core

namespace WebKanBanCOM
{
    /// <summary>
    /// Provides database access for SQLite.
    /// Handles connection management, query execution, and JSON conversion.
    /// </summary>
    internal class SqliteDataProvider : IDisposable
    {
        private string _connectionString;
        private bool _disposed;

        public string LastError { get; private set; }

        public SqliteDataProvider()
        {
            LastError = string.Empty;
        }

        /// <summary>
        /// Sets the connection parameters.
        /// For SQLite, server parameter is the database file path.
        /// </summary>
        public void SetConnection(string server, string database, string user, string password)
        {
            // For SQLite, use server as the data source path
            // database parameter can be combined or ignored
            string dataSource = string.IsNullOrEmpty(database) ? server : database;

            var builder = new SQLiteConnectionStringBuilder
            {
                DataSource = dataSource,
                Version = 3,
                Pooling = true,
                DefaultTimeout = 30
            };

            // SQLite doesn't use traditional authentication, but password can set encryption
            if (!string.IsNullOrEmpty(password))
            {
                builder.Password = password;
            }

            _connectionString = builder.ConnectionString;
        }

        /// <summary>
        /// Tests the database connection.
        /// </summary>
        public bool TestConnection()
        {
            try
            {
                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    return true;
                }
            }
            catch (Exception ex)
            {
                LastError = $"Connection failed: {ex.Message}";
                return false;
            }
        }

        /// <summary>
        /// Ensures the KanbanCards table exists, creating it if necessary.
        /// </summary>
        public bool EnsureKanbanTableExists()
        {
            try
            {
                string sql = @"
                    CREATE TABLE IF NOT EXISTS KanbanCards (
                        id INTEGER PRIMARY KEY,
                        title TEXT NOT NULL,
                        [column] TEXT NOT NULL DEFAULT 'todo',
                        priority TEXT DEFAULT 'normal',
                        color TEXT DEFAULT '#1976d2',
                        dueDate TEXT,
                        swimlane TEXT,
                        [order] INTEGER DEFAULT 0
                    )";

                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        cmd.ExecuteNonQuery();
                    }

                    // Migration: Add description column if it doesn't exist
                    bool hasDescription = false;
                    using (var cmd = new SQLiteCommand("PRAGMA table_info(KanbanCards)", conn))
                    {
                        using (var reader = cmd.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                                if (reader["name"].ToString() == "description")
                                {
                                    hasDescription = true;
                                    break;
                                }
                            }
                        }
                    }

                    if (!hasDescription)
                    {
                        using (var cmd = new SQLiteCommand("ALTER TABLE KanbanCards ADD COLUMN description TEXT", conn))
                        {
                            cmd.ExecuteNonQuery();
                        }
                    }

                    // Migration: Add salespersonId column if it doesn't exist
                    bool hasSalespersonId = false;
                    using (var cmd = new SQLiteCommand("PRAGMA table_info(KanbanCards)", conn))
                    {
                        using (var reader = cmd.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                                if (reader["name"].ToString() == "salespersonId")
                                {
                                    hasSalespersonId = true;
                                    break;
                                }
                            }
                        }
                    }

                    if (!hasSalespersonId)
                    {
                        using (var cmd = new SQLiteCommand("ALTER TABLE KanbanCards ADD COLUMN salespersonId INTEGER DEFAULT NULL", conn))
                        {
                            cmd.ExecuteNonQuery();
                        }
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                LastError = $"Table creation failed: {ex.Message}";
                return false;
            }
        }

        /// <summary>
        /// Ensures the KanbanBoards table exists, creating it if necessary.
        /// </summary>
        public bool EnsureBoardsTableExists()
        {
            try
            {
                string sql = @"
                    CREATE TABLE IF NOT EXISTS KanbanBoards (
                        id TEXT PRIMARY KEY,
                        name TEXT NOT NULL,
                        backgroundColorHex TEXT DEFAULT '#ffffff',
                        isDefault INTEGER DEFAULT 0,
                        displayOrder INTEGER DEFAULT 0,
                        createdAt TEXT DEFAULT CURRENT_TIMESTAMP,
                        updatedAt TEXT DEFAULT CURRENT_TIMESTAMP
                    )";

                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        cmd.ExecuteNonQuery();
                    }

                    // Migration: Add swimlanesEnabled column if it doesn't exist
                    bool hasSwimlanesEnabled = false;
                    using (var cmd = new SQLiteCommand("PRAGMA table_info(KanbanBoards)", conn))
                    {
                        using (var reader = cmd.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                                if (reader["name"].ToString() == "swimlanesEnabled")
                                {
                                    hasSwimlanesEnabled = true;
                                    break;
                                }
                            }
                        }
                    }

                    if (!hasSwimlanesEnabled)
                    {
                        using (var cmd = new SQLiteCommand("ALTER TABLE KanbanBoards ADD COLUMN swimlanesEnabled INTEGER DEFAULT 0", conn))
                        {
                            cmd.ExecuteNonQuery();
                        }
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                LastError = $"Boards table creation failed: {ex.Message}";
                return false;
            }
        }

        /// <summary>
        /// Ensures the KanbanBoardSalespeople junction table exists.
        /// </summary>
        public bool EnsureBoardSalespeopleTableExists()
        {
            try
            {
                string sql = @"
                    CREATE TABLE IF NOT EXISTS KanbanBoardSalespeople (
                        boardId TEXT NOT NULL,
                        salespersonId INTEGER NOT NULL,
                        displayOrder INTEGER DEFAULT 0,
                        PRIMARY KEY (boardId, salespersonId)
                    )";

                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        cmd.ExecuteNonQuery();
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                LastError = $"BoardSalespeople table creation failed: {ex.Message}";
                return false;
            }
        }

        /// <summary>
        /// Migrates the schema to support multiple boards.
        /// Adds boardId column to KanbanColumns and KanbanCards tables if not present.
        /// Creates a default board and assigns all existing records to it.
        /// </summary>
        public bool MigrateToBoardSchema()
        {
            try
            {
                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var transaction = conn.BeginTransaction())
                    {
                        try
                        {
                            // Check if boardId column exists in KanbanColumns
                            bool columnsHasBoardId = false;
                            using (var cmd = new SQLiteCommand("PRAGMA table_info(KanbanColumns)", conn, transaction))
                            {
                                using (var reader = cmd.ExecuteReader())
                                {
                                    while (reader.Read())
                                    {
                                        if (reader["name"].ToString() == "boardId")
                                        {
                                            columnsHasBoardId = true;
                                            break;
                                        }
                                    }
                                }
                            }

                            // Add boardId column to KanbanColumns if it doesn't exist
                            if (!columnsHasBoardId)
                            {
                                using (var cmd = new SQLiteCommand("ALTER TABLE KanbanColumns ADD COLUMN boardId TEXT DEFAULT NULL", conn, transaction))
                                {
                                    cmd.ExecuteNonQuery();
                                }
                            }

                            // Check if boardId column exists in KanbanCards
                            bool cardsHasBoardId = false;
                            using (var cmd = new SQLiteCommand("PRAGMA table_info(KanbanCards)", conn, transaction))
                            {
                                using (var reader = cmd.ExecuteReader())
                                {
                                    while (reader.Read())
                                    {
                                        if (reader["name"].ToString() == "boardId")
                                        {
                                            cardsHasBoardId = true;
                                            break;
                                        }
                                    }
                                }
                            }

                            // Add boardId column to KanbanCards if it doesn't exist
                            if (!cardsHasBoardId)
                            {
                                using (var cmd = new SQLiteCommand("ALTER TABLE KanbanCards ADD COLUMN boardId TEXT DEFAULT NULL", conn, transaction))
                                {
                                    cmd.ExecuteNonQuery();
                                }
                            }

                            // Check if a default board exists
                            string defaultBoardId = null;
                            using (var cmd = new SQLiteCommand("SELECT id FROM KanbanBoards WHERE isDefault = 1 LIMIT 1", conn, transaction))
                            {
                                var result = cmd.ExecuteScalar();
                                if (result != null)
                                {
                                    defaultBoardId = result.ToString();
                                }
                            }

                            // Create default board if none exists
                            if (string.IsNullOrEmpty(defaultBoardId))
                            {
                                defaultBoardId = Guid.NewGuid().ToString();
                                using (var cmd = new SQLiteCommand(@"
                                    INSERT INTO KanbanBoards (id, name, backgroundColorHex, isDefault, displayOrder)
                                    VALUES (@id, @name, @backgroundColor, 1, 0)", conn, transaction))
                                {
                                    cmd.Parameters.AddWithValue("@id", defaultBoardId);
                                    cmd.Parameters.AddWithValue("@name", "Default Board");
                                    cmd.Parameters.AddWithValue("@backgroundColor", "#ffffff");
                                    cmd.ExecuteNonQuery();
                                }
                            }

                            // Update all existing columns with NULL boardId to use the default board
                            using (var cmd = new SQLiteCommand("UPDATE KanbanColumns SET boardId = @boardId WHERE boardId IS NULL", conn, transaction))
                            {
                                cmd.Parameters.AddWithValue("@boardId", defaultBoardId);
                                cmd.ExecuteNonQuery();
                            }

                            // Update all existing cards with NULL boardId to use the default board
                            using (var cmd = new SQLiteCommand("UPDATE KanbanCards SET boardId = @boardId WHERE boardId IS NULL", conn, transaction))
                            {
                                cmd.Parameters.AddWithValue("@boardId", defaultBoardId);
                                cmd.ExecuteNonQuery();
                            }

                            transaction.Commit();
                            return true;
                        }
                        catch
                        {
                            transaction.Rollback();
                            throw;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LastError = $"Board schema migration failed: {ex.Message}";
                return false;
            }
        }

        /// <summary>
        /// Ensures all column management tables exist, creating them if necessary.
        /// Creates KanbanColumns, KanbanColumnTemplates, KanbanAutomationRules,
        /// KanbanCustomFields, and KanbanCustomFieldValues tables.
        /// </summary>
        public bool EnsureColumnTablesExist()
        {
            try
            {
                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();

                    // Core columns table
                    string columnsTableSql = @"
                        CREATE TABLE IF NOT EXISTS KanbanColumns (
                            id TEXT PRIMARY KEY,
                            title TEXT NOT NULL,
                            displayOrder INTEGER DEFAULT 0,
                            wipLimit INTEGER DEFAULT 0,
                            headerColor TEXT DEFAULT '#ebecf0',
                            headerTextColor TEXT DEFAULT '#172b4d',
                            isCollapsed INTEGER DEFAULT 0,
                            description TEXT,
                            createdAt TEXT DEFAULT CURRENT_TIMESTAMP,
                            updatedAt TEXT DEFAULT CURRENT_TIMESTAMP
                        )";

                    using (var cmd = new SQLiteCommand(columnsTableSql, conn))
                    {
                        cmd.ExecuteNonQuery();
                    }

                    // Card templates per column
                    string templatesTableSql = @"
                        CREATE TABLE IF NOT EXISTS KanbanColumnTemplates (
                            id INTEGER PRIMARY KEY AUTOINCREMENT,
                            columnId TEXT NOT NULL UNIQUE,
                            defaultPriority TEXT DEFAULT 'normal',
                            defaultColor TEXT DEFAULT '#1976d2',
                            defaultDueDaysFromNow INTEGER,
                            defaultSwimlane TEXT,
                            FOREIGN KEY (columnId) REFERENCES KanbanColumns(id) ON DELETE CASCADE
                        )";

                    using (var cmd = new SQLiteCommand(templatesTableSql, conn))
                    {
                        cmd.ExecuteNonQuery();
                    }

                    // Automation rules per column
                    string automationTableSql = @"
                        CREATE TABLE IF NOT EXISTS KanbanAutomationRules (
                            id INTEGER PRIMARY KEY AUTOINCREMENT,
                            columnId TEXT NOT NULL,
                            ruleName TEXT NOT NULL,
                            triggerType TEXT NOT NULL,
                            actionType TEXT NOT NULL,
                            actionConfig TEXT NOT NULL,
                            isEnabled INTEGER DEFAULT 1,
                            displayOrder INTEGER DEFAULT 0,
                            FOREIGN KEY (columnId) REFERENCES KanbanColumns(id) ON DELETE CASCADE
                        )";

                    using (var cmd = new SQLiteCommand(automationTableSql, conn))
                    {
                        cmd.ExecuteNonQuery();
                    }

                    // Custom fields definition
                    string customFieldsTableSql = @"
                        CREATE TABLE IF NOT EXISTS KanbanCustomFields (
                            id INTEGER PRIMARY KEY AUTOINCREMENT,
                            fieldName TEXT NOT NULL UNIQUE,
                            fieldLabel TEXT NOT NULL,
                            fieldType TEXT NOT NULL,
                            fieldOptions TEXT,
                            isRequired INTEGER DEFAULT 0,
                            displayOrder INTEGER DEFAULT 0
                        )";

                    using (var cmd = new SQLiteCommand(customFieldsTableSql, conn))
                    {
                        cmd.ExecuteNonQuery();
                    }

                    // Custom field values (per card)
                    string customFieldValuesTableSql = @"
                        CREATE TABLE IF NOT EXISTS KanbanCustomFieldValues (
                            id INTEGER PRIMARY KEY AUTOINCREMENT,
                            fieldId INTEGER NOT NULL,
                            cardId INTEGER NOT NULL,
                            fieldValue TEXT,
                            FOREIGN KEY (fieldId) REFERENCES KanbanCustomFields(id) ON DELETE CASCADE,
                            FOREIGN KEY (cardId) REFERENCES KanbanCards(id) ON DELETE CASCADE
                        )";

                    using (var cmd = new SQLiteCommand(customFieldValuesTableSql, conn))
                    {
                        cmd.ExecuteNonQuery();
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                LastError = $"Column tables creation failed: {ex.Message}";
                return false;
            }
        }

        /// <summary>
        /// Saves a list of cards to the KanbanCards table using INSERT OR REPLACE.
        /// </summary>
        public bool SaveCards(string cardsJson)
        {
            try
            {
                var cards = JsonConvert.DeserializeObject<List<Dictionary<string, object>>>(cardsJson);
                if (cards == null || cards.Count == 0)
                {
                    // No cards to save - just return (don't delete existing cards from other boards)
                    return true;
                }

                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var transaction = conn.BeginTransaction())
                    {
                        try
                        {
                            // Insert or update cards (preserves cards from other boards)
                            foreach (var card in cards)
                            {
                                string insertSql = @"
                                    INSERT OR REPLACE INTO KanbanCards (id, title, [column], priority, color, dueDate, swimlane, [order], description)
                                    VALUES (@id, @title, @column, @priority, @color, @dueDate, @swimlane, @order, @description)";

                                using (var insertCmd = new SQLiteCommand(insertSql, conn, transaction))
                                {
                                    insertCmd.Parameters.AddWithValue("@id", card.ContainsKey("id") ? Convert.ToInt32(card["id"]) : 0);
                                    insertCmd.Parameters.AddWithValue("@title", card.ContainsKey("title") ? card["title"]?.ToString() ?? "" : "");
                                    insertCmd.Parameters.AddWithValue("@column", card.ContainsKey("column") ? card["column"]?.ToString() ?? "todo" : "todo");
                                    insertCmd.Parameters.AddWithValue("@priority", card.ContainsKey("priority") ? card["priority"]?.ToString() ?? "normal" : "normal");
                                    insertCmd.Parameters.AddWithValue("@color", card.ContainsKey("color") ? card["color"]?.ToString() ?? "#1976d2" : "#1976d2");
                                    insertCmd.Parameters.AddWithValue("@dueDate", card.ContainsKey("dueDate") ? card["dueDate"]?.ToString() ?? "" : "");
                                    insertCmd.Parameters.AddWithValue("@swimlane", card.ContainsKey("swimlane") ? card["swimlane"]?.ToString() ?? "" : "");
                                    insertCmd.Parameters.AddWithValue("@order", card.ContainsKey("order") ? Convert.ToInt32(card["order"]) : 0);
                                    insertCmd.Parameters.AddWithValue("@description", card.ContainsKey("description") ? card["description"]?.ToString() ?? "" : "");
                                    insertCmd.ExecuteNonQuery();
                                }
                            }

                            transaction.Commit();
                            return true;
                        }
                        catch
                        {
                            transaction.Rollback();
                            throw;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LastError = $"Save cards failed: {ex.Message}";
                return false;
            }
        }

        /// <summary>
        /// Updates a card's column and order position in the database.
        /// </summary>
        public bool UpdateCardPosition(int cardId, string column, int order, string swimlane = "", int? salespersonId = null)
        {
            try
            {
                string sql = @"UPDATE KanbanCards
                               SET [column] = @column, [order] = @order, swimlane = @swimlane, salespersonId = @salespersonId
                               WHERE id = @id";

                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@id", cardId);
                        cmd.Parameters.AddWithValue("@column", column ?? "");
                        cmd.Parameters.AddWithValue("@order", order);
                        cmd.Parameters.AddWithValue("@swimlane", swimlane ?? "");
                        cmd.Parameters.AddWithValue("@salespersonId", (object)salespersonId ?? DBNull.Value);
                        int affected = cmd.ExecuteNonQuery();

                        if (affected == 0)
                        {
                            LastError = $"UpdateCardPosition: No rows affected for cardId={cardId}. Card may not exist in database.";
                        }

                        return affected > 0;
                    }
                }
            }
            catch (Exception ex)
            {
                LastError = $"UpdateCardPosition failed: {ex.Message}";
                return false;
            }
        }

        /// <summary>
        /// Gets the total count of records for a query.
        /// </summary>
        public int GetTotalCount(string tableName, string whereClause = null)
        {
            try
            {
                string sql = $"SELECT COUNT(*) FROM [{tableName}]";
                if (!string.IsNullOrEmpty(whereClause))
                {
                    sql += $" WHERE {whereClause}";
                }

                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        return Convert.ToInt32(cmd.ExecuteScalar());
                    }
                }
            }
            catch (Exception ex)
            {
                LastError = $"Count query failed: {ex.Message}";
                return 0;
            }
        }

        /// <summary>
        /// Gets the total count for a custom query.
        /// </summary>
        public int GetTotalCountForQuery(string baseQuery, string whereClause = null)
        {
            try
            {
                string countQuery = $"SELECT COUNT(*) FROM ({baseQuery}) AS CountQuery";
                if (!string.IsNullOrEmpty(whereClause))
                {
                    countQuery = $"SELECT COUNT(*) FROM ({baseQuery} WHERE {whereClause}) AS CountQuery";
                }

                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(countQuery, conn))
                    {
                        return Convert.ToInt32(cmd.ExecuteScalar());
                    }
                }
            }
            catch (Exception ex)
            {
                LastError = $"Count query failed: {ex.Message}";
                return 0;
            }
        }

        /// <summary>
        /// Executes a paged query and returns results as JSON.
        /// </summary>
        public string ExecutePagedQuery(string tableName, string columns, string keyField,
            int skip, int take, string orderBy = null, string whereClause = null)
        {
            try
            {
                // Build the query with LIMIT/OFFSET for paging
                string sql = $"SELECT {columns} FROM [{tableName}]";

                if (!string.IsNullOrEmpty(whereClause))
                {
                    sql += $" WHERE {whereClause}";
                }

                // ORDER BY is required for consistent paging
                if (string.IsNullOrEmpty(orderBy))
                {
                    orderBy = keyField;
                }
                sql += $" ORDER BY {orderBy}";
                sql += $" LIMIT {take} OFFSET {skip}";

                return ExecuteQueryToJson(sql);
            }
            catch (Exception ex)
            {
                LastError = $"Query failed: {ex.Message}";
                return "[]";
            }
        }

        /// <summary>
        /// Executes a custom paged query and returns results as JSON.
        /// </summary>
        public string ExecuteCustomPagedQuery(string baseQuery, string keyField,
            int skip, int take, string orderBy = null, string whereClause = null)
        {
            try
            {
                string sql = baseQuery;

                if (!string.IsNullOrEmpty(whereClause))
                {
                    // Check if baseQuery already has WHERE
                    if (baseQuery.ToUpper().Contains(" WHERE "))
                    {
                        sql += $" AND {whereClause}";
                    }
                    else
                    {
                        sql += $" WHERE {whereClause}";
                    }
                }

                // ORDER BY is required for consistent paging
                if (string.IsNullOrEmpty(orderBy))
                {
                    orderBy = keyField;
                }
                sql += $" ORDER BY {orderBy}";
                sql += $" LIMIT {take} OFFSET {skip}";

                return ExecuteQueryToJson(sql);
            }
            catch (Exception ex)
            {
                LastError = $"Query failed: {ex.Message}";
                return "[]";
            }
        }

        /// <summary>
        /// Executes a SQL query and returns results as JSON array.
        /// </summary>
        public string ExecuteQueryToJson(string sql)
        {
            try
            {
                var results = new List<Dictionary<string, object>>();

                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        cmd.CommandTimeout = 60;
                        using (var reader = cmd.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                                var row = new Dictionary<string, object>();
                                for (int i = 0; i < reader.FieldCount; i++)
                                {
                                    string fieldName = reader.GetName(i);
                                    object value = reader.IsDBNull(i) ? null : reader.GetValue(i);

                                    // Trim string values
                                    if (value is string strValue)
                                    {
                                        value = strValue.Trim();
                                    }

                                    row[fieldName] = value;
                                }
                                results.Add(row);
                            }
                        }
                    }
                }

                return JsonConvert.SerializeObject(results);
            }
            catch (Exception ex)
            {
                LastError = $"Query execution failed: {ex.Message}";
                return "[]";
            }
        }

        /// <summary>
        /// Executes a non-query SQL statement (INSERT, UPDATE, DELETE).
        /// </summary>
        public int ExecuteNonQuery(string sql)
        {
            try
            {
                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        return cmd.ExecuteNonQuery();
                    }
                }
            }
            catch (Exception ex)
            {
                LastError = $"Execute failed: {ex.Message}";
                return -1;
            }
        }

        /// <summary>
        /// Gets column metadata for a table.
        /// </summary>
        public string GetColumnMetadata(string tableName)
        {
            try
            {
                string sql = $"PRAGMA table_info([{tableName}])";
                var results = new List<Dictionary<string, object>>();

                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        using (var reader = cmd.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                                var row = new Dictionary<string, object>
                                {
                                    ["name"] = reader["name"].ToString(),
                                    ["dataType"] = reader["type"].ToString(),
                                    ["maxLength"] = null,
                                    ["nullable"] = reader["notnull"].ToString() == "0"
                                };
                                results.Add(row);
                            }
                        }
                    }
                }

                return JsonConvert.SerializeObject(results);
            }
            catch (Exception ex)
            {
                LastError = $"Metadata query failed: {ex.Message}";
                return "[]";
            }
        }

        /// <summary>
        /// Saves or updates a column using INSERT OR REPLACE.
        /// </summary>
        /// <param name="id">Column ID</param>
        /// <param name="title">Column title</param>
        /// <param name="displayOrder">Display order</param>
        /// <param name="wipLimit">WIP limit (0 = unlimited)</param>
        /// <param name="headerColor">Header background color</param>
        /// <param name="headerTextColor">Header text color</param>
        /// <param name="isCollapsed">Whether column is collapsed</param>
        /// <param name="description">Column description</param>
        /// <param name="boardId">Board ID this column belongs to (optional for backward compatibility)</param>
        public bool SaveColumn(string id, string title, int displayOrder, int wipLimit,
            string headerColor, string headerTextColor, bool isCollapsed, string description, string boardId = null)
        {
            try
            {
                string sql = @"
                    INSERT OR REPLACE INTO KanbanColumns
                    (id, title, displayOrder, wipLimit, headerColor, headerTextColor, isCollapsed, description, boardId)
                    VALUES (@id, @title, @displayOrder, @wipLimit, @headerColor, @headerTextColor, @isCollapsed, @description, @boardId)";

                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@id", id);
                        cmd.Parameters.AddWithValue("@title", title);
                        cmd.Parameters.AddWithValue("@displayOrder", displayOrder);
                        cmd.Parameters.AddWithValue("@wipLimit", wipLimit);
                        cmd.Parameters.AddWithValue("@headerColor", headerColor ?? "");
                        cmd.Parameters.AddWithValue("@headerTextColor", headerTextColor ?? "");
                        cmd.Parameters.AddWithValue("@isCollapsed", isCollapsed ? 1 : 0);
                        cmd.Parameters.AddWithValue("@description", description ?? "");
                        cmd.Parameters.AddWithValue("@boardId", (object)boardId ?? DBNull.Value);
                        cmd.ExecuteNonQuery();
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                LastError = $"Save column failed: {ex.Message}";
                return false;
            }
        }

        /// <summary>
        /// Loads all columns ordered by displayOrder and returns as JSON array.
        /// </summary>
        public string LoadColumns()
        {
            try
            {
                string sql = "SELECT * FROM KanbanColumns ORDER BY displayOrder";
                return ExecuteQueryToJson(sql);
            }
            catch (Exception ex)
            {
                LastError = $"Load columns failed: {ex.Message}";
                return "[]";
            }
        }

        /// <summary>
        /// Deletes a column by ID and returns rows affected.
        /// </summary>
        public int DeleteColumn(string columnId)
        {
            try
            {
                string sql = "DELETE FROM KanbanColumns WHERE id = @id";

                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@id", columnId);
                        return cmd.ExecuteNonQuery();
                    }
                }
            }
            catch (Exception ex)
            {
                LastError = $"Delete column failed: {ex.Message}";
                return -1;
            }
        }

        /// <summary>
        /// Counts cards in a specific column.
        /// </summary>
        public int GetColumnCardCount(string columnId)
        {
            try
            {
                string sql = "SELECT COUNT(*) FROM KanbanCards WHERE [column] = @columnId";

                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@columnId", columnId);
                        return Convert.ToInt32(cmd.ExecuteScalar());
                    }
                }
            }
            catch (Exception ex)
            {
                LastError = $"Get column card count failed: {ex.Message}";
                return -1;
            }
        }

        /// <summary>
        /// Saves card template for a column.
        /// </summary>
        public bool SaveColumnTemplate(string columnId, string defaultPriority, string defaultColor,
            int? defaultDueDaysFromNow, string defaultSwimlane)
        {
            try
            {
                string sql = @"
                    INSERT OR REPLACE INTO KanbanColumnTemplates
                    (columnId, defaultPriority, defaultColor, defaultDueDaysFromNow, defaultSwimlane)
                    VALUES (@columnId, @defaultPriority, @defaultColor, @defaultDueDaysFromNow, @defaultSwimlane)";

                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@columnId", columnId);
                        cmd.Parameters.AddWithValue("@defaultPriority", defaultPriority ?? "");
                        cmd.Parameters.AddWithValue("@defaultColor", defaultColor ?? "");
                        cmd.Parameters.AddWithValue("@defaultDueDaysFromNow",
                            defaultDueDaysFromNow.HasValue ? (object)defaultDueDaysFromNow.Value : DBNull.Value);
                        cmd.Parameters.AddWithValue("@defaultSwimlane", defaultSwimlane ?? "");
                        cmd.ExecuteNonQuery();
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                LastError = $"Save column template failed: {ex.Message}";
                return false;
            }
        }

        /// <summary>
        /// Loads template for a column as JSON string.
        /// </summary>
        public string LoadColumnTemplate(string columnId)
        {
            try
            {
                string sql = "SELECT * FROM KanbanColumnTemplates WHERE columnId = @columnId";

                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@columnId", columnId);

                        using (var reader = cmd.ExecuteReader())
                        {
                            if (reader.Read())
                            {
                                var template = new Dictionary<string, object>();
                                for (int i = 0; i < reader.FieldCount; i++)
                                {
                                    string fieldName = reader.GetName(i);
                                    object value = reader.IsDBNull(i) ? null : reader.GetValue(i);

                                    // Trim string values
                                    if (value is string strValue)
                                    {
                                        value = strValue.Trim();
                                    }

                                    template[fieldName] = value;
                                }
                                return JsonConvert.SerializeObject(template);
                            }
                        }
                    }
                }

                // Return empty object if no template found
                return "{}";
            }
            catch (Exception ex)
            {
                LastError = $"Load column template failed: {ex.Message}";
                return "{}";
            }
        }

        /// <summary>
        /// Saves or inserts an automation rule and returns the rule ID.
        /// </summary>
        public int SaveAutomationRule(string columnId, string ruleName, string triggerType,
            string actionType, string actionConfig, bool isEnabled, int displayOrder)
        {
            try
            {
                string sql = @"
                    INSERT INTO KanbanAutomationRules
                    (columnId, ruleName, triggerType, actionType, actionConfig, isEnabled, displayOrder)
                    VALUES (@columnId, @ruleName, @triggerType, @actionType, @actionConfig, @isEnabled, @displayOrder);
                    SELECT last_insert_rowid();";

                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@columnId", columnId);
                        cmd.Parameters.AddWithValue("@ruleName", ruleName ?? "");
                        cmd.Parameters.AddWithValue("@triggerType", triggerType ?? "");
                        cmd.Parameters.AddWithValue("@actionType", actionType ?? "");
                        cmd.Parameters.AddWithValue("@actionConfig", actionConfig ?? "");
                        cmd.Parameters.AddWithValue("@isEnabled", isEnabled ? 1 : 0);
                        cmd.Parameters.AddWithValue("@displayOrder", displayOrder);

                        return Convert.ToInt32(cmd.ExecuteScalar());
                    }
                }
            }
            catch (Exception ex)
            {
                LastError = $"Save automation rule failed: {ex.Message}";
                return -1;
            }
        }

        /// <summary>
        /// Updates an existing automation rule.
        /// </summary>
        public bool UpdateAutomationRule(int ruleId, string columnId, string ruleName, string triggerType,
            string actionType, string actionConfig, bool isEnabled, int displayOrder)
        {
            try
            {
                string sql = @"UPDATE KanbanAutomationRules
                               SET columnId = @columnId, ruleName = @ruleName, triggerType = @triggerType,
                                   actionType = @actionType, actionConfig = @actionConfig,
                                   isEnabled = @isEnabled, displayOrder = @displayOrder
                               WHERE id = @id";

                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@id", ruleId);
                        cmd.Parameters.AddWithValue("@columnId", columnId ?? "");
                        cmd.Parameters.AddWithValue("@ruleName", ruleName ?? "");
                        cmd.Parameters.AddWithValue("@triggerType", triggerType ?? "");
                        cmd.Parameters.AddWithValue("@actionType", actionType ?? "");
                        cmd.Parameters.AddWithValue("@actionConfig", actionConfig ?? "{}");
                        cmd.Parameters.AddWithValue("@isEnabled", isEnabled ? 1 : 0);
                        cmd.Parameters.AddWithValue("@displayOrder", displayOrder);
                        int affected = cmd.ExecuteNonQuery();

                        if (affected == 0)
                        {
                            LastError = $"UpdateAutomationRule: No rows affected for ruleId={ruleId}";
                        }
                        return affected > 0;
                    }
                }
            }
            catch (Exception ex)
            {
                LastError = $"UpdateAutomationRule failed: {ex.Message}";
                return false;
            }
        }

        /// <summary>
        /// Loads all automation rules for a column as JSON array string.
        /// </summary>
        public string LoadAutomationRules(string columnId)
        {
            try
            {
                string sql = "SELECT * FROM KanbanAutomationRules WHERE columnId = @columnId ORDER BY displayOrder";

                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@columnId", columnId);

                        var results = new List<Dictionary<string, object>>();
                        using (var reader = cmd.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                                var row = new Dictionary<string, object>();
                                for (int i = 0; i < reader.FieldCount; i++)
                                {
                                    string fieldName = reader.GetName(i);
                                    object value = reader.IsDBNull(i) ? null : reader.GetValue(i);

                                    // Trim string values
                                    if (value is string strValue)
                                    {
                                        value = strValue.Trim();
                                    }

                                    row[fieldName] = value;
                                }
                                results.Add(row);
                            }
                        }

                        return JsonConvert.SerializeObject(results);
                    }
                }
            }
            catch (Exception ex)
            {
                LastError = $"Load automation rules failed: {ex.Message}";
                return "[]";
            }
        }

        /// <summary>
        /// Deletes an automation rule by ID.
        /// </summary>
        public int DeleteAutomationRule(int ruleId)
        {
            try
            {
                string sql = "DELETE FROM KanbanAutomationRules WHERE id = @id";

                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@id", ruleId);
                        return cmd.ExecuteNonQuery();
                    }
                }
            }
            catch (Exception ex)
            {
                LastError = $"Delete automation rule failed: {ex.Message}";
                return -1;
            }
        }

        /// <summary>
        /// Saves or updates a board using INSERT OR REPLACE.
        /// </summary>
        /// <param name="boardId">Board ID</param>
        /// <param name="name">Board name</param>
        /// <param name="backgroundColor">Background color hex</param>
        /// <param name="isDefault">Whether this is the default board</param>
        /// <param name="displayOrder">Display order</param>
        /// <param name="swimlanesEnabled">Whether swimlanes are enabled for this board</param>
        public bool SaveBoard(string boardId, string name, string backgroundColor, bool isDefault, int displayOrder, bool swimlanesEnabled = false)
        {
            try
            {
                string sql = @"
                    INSERT OR REPLACE INTO KanbanBoards
                    (id, name, backgroundColorHex, isDefault, displayOrder, swimlanesEnabled, updatedAt)
                    VALUES (@id, @name, @backgroundColor, @isDefault, @displayOrder, @swimlanesEnabled, CURRENT_TIMESTAMP)";

                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@id", boardId);
                        cmd.Parameters.AddWithValue("@name", name);
                        cmd.Parameters.AddWithValue("@backgroundColor", backgroundColor ?? "#ffffff");
                        cmd.Parameters.AddWithValue("@isDefault", isDefault ? 1 : 0);
                        cmd.Parameters.AddWithValue("@displayOrder", displayOrder);
                        cmd.Parameters.AddWithValue("@swimlanesEnabled", swimlanesEnabled ? 1 : 0);
                        cmd.ExecuteNonQuery();
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                LastError = $"Save board failed: {ex.Message}";
                return false;
            }
        }

        /// <summary>
        /// Loads all boards ordered by displayOrder and returns as JSON array.
        /// </summary>
        public string LoadBoards()
        {
            try
            {
                string sql = "SELECT * FROM KanbanBoards ORDER BY displayOrder";
                return ExecuteQueryToJson(sql);
            }
            catch (Exception ex)
            {
                LastError = $"Load boards failed: {ex.Message}";
                return "[]";
            }
        }

        /// <summary>
        /// Loads a specific board by ID and returns as JSON object.
        /// </summary>
        public string LoadBoard(string boardId)
        {
            try
            {
                string sql = "SELECT * FROM KanbanBoards WHERE id = @boardId";

                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@boardId", boardId);

                        using (var reader = cmd.ExecuteReader())
                        {
                            if (reader.Read())
                            {
                                var board = new Dictionary<string, object>();
                                for (int i = 0; i < reader.FieldCount; i++)
                                {
                                    string fieldName = reader.GetName(i);
                                    object value = reader.IsDBNull(i) ? null : reader.GetValue(i);

                                    // Trim string values
                                    if (value is string strValue)
                                    {
                                        value = strValue.Trim();
                                    }

                                    board[fieldName] = value;
                                }
                                return JsonConvert.SerializeObject(board);
                            }
                        }
                    }
                }

                // Return empty object if no board found
                return "{}";
            }
            catch (Exception ex)
            {
                LastError = $"Load board failed: {ex.Message}";
                return "{}";
            }
        }

        /// <summary>
        /// Deletes a board by ID and all associated columns and cards.
        /// Returns the number of rows affected in the boards table.
        /// </summary>
        public int DeleteBoard(string boardId)
        {
            try
            {
                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var transaction = conn.BeginTransaction())
                    {
                        try
                        {
                            // Delete cards associated with columns in this board
                            string deleteCardsSql = @"
                                DELETE FROM KanbanCards
                                WHERE [column] IN (SELECT id FROM KanbanColumns WHERE boardId = @boardId)";

                            using (var cmd = new SQLiteCommand(deleteCardsSql, conn, transaction))
                            {
                                cmd.Parameters.AddWithValue("@boardId", boardId);
                                cmd.ExecuteNonQuery();
                            }

                            // Delete columns associated with this board
                            string deleteColumnsSql = "DELETE FROM KanbanColumns WHERE boardId = @boardId";

                            using (var cmd = new SQLiteCommand(deleteColumnsSql, conn, transaction))
                            {
                                cmd.Parameters.AddWithValue("@boardId", boardId);
                                cmd.ExecuteNonQuery();
                            }

                            // Delete the board itself
                            string deleteBoardSql = "DELETE FROM KanbanBoards WHERE id = @boardId";

                            int affected;
                            using (var cmd = new SQLiteCommand(deleteBoardSql, conn, transaction))
                            {
                                cmd.Parameters.AddWithValue("@boardId", boardId);
                                affected = cmd.ExecuteNonQuery();
                            }

                            transaction.Commit();
                            return affected;
                        }
                        catch
                        {
                            transaction.Rollback();
                            throw;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LastError = $"Delete board failed: {ex.Message}";
                return -1;
            }
        }

        /// <summary>
        /// Sets a board as the default board.
        /// Clears the default flag from all other boards.
        /// </summary>
        public bool SetDefaultBoard(string boardId)
        {
            try
            {
                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var transaction = conn.BeginTransaction())
                    {
                        try
                        {
                            // Clear all default flags
                            using (var cmd = new SQLiteCommand("UPDATE KanbanBoards SET isDefault = 0", conn, transaction))
                            {
                                cmd.ExecuteNonQuery();
                            }

                            // Set the specified board as default
                            using (var cmd = new SQLiteCommand("UPDATE KanbanBoards SET isDefault = 1 WHERE id = @boardId", conn, transaction))
                            {
                                cmd.Parameters.AddWithValue("@boardId", boardId);
                                cmd.ExecuteNonQuery();
                            }

                            transaction.Commit();
                            return true;
                        }
                        catch
                        {
                            transaction.Rollback();
                            throw;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LastError = $"Set default board failed: {ex.Message}";
                return false;
            }
        }

        /// <summary>
        /// Gets the ID of the default board.
        /// If no default board is set, returns the first board's ID.
        /// If no boards exist, returns null.
        /// </summary>
        public string GetDefaultBoardId()
        {
            try
            {
                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();

                    // Try to get the default board
                    using (var cmd = new SQLiteCommand("SELECT id FROM KanbanBoards WHERE isDefault = 1 LIMIT 1", conn))
                    {
                        var result = cmd.ExecuteScalar();
                        if (result != null)
                        {
                            return result.ToString();
                        }
                    }

                    // If no default board, get the first board by displayOrder
                    using (var cmd = new SQLiteCommand("SELECT id FROM KanbanBoards ORDER BY displayOrder LIMIT 1", conn))
                    {
                        var result = cmd.ExecuteScalar();
                        if (result != null)
                        {
                            return result.ToString();
                        }
                    }

                    // No boards exist
                    return null;
                }
            }
            catch (Exception ex)
            {
                LastError = $"Get default board ID failed: {ex.Message}";
                return null;
            }
        }

        /// <summary>
        /// Loads all columns for a specific board ordered by displayOrder and returns as JSON array.
        /// </summary>
        public string LoadColumnsForBoard(string boardId)
        {
            try
            {
                string sql = "SELECT * FROM KanbanColumns WHERE boardId = @boardId ORDER BY displayOrder";

                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@boardId", boardId);

                        var results = new List<Dictionary<string, object>>();
                        using (var reader = cmd.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                                var row = new Dictionary<string, object>();
                                for (int i = 0; i < reader.FieldCount; i++)
                                {
                                    string fieldName = reader.GetName(i);
                                    object value = reader.IsDBNull(i) ? null : reader.GetValue(i);

                                    // Trim string values
                                    if (value is string strValue)
                                    {
                                        value = strValue.Trim();
                                    }

                                    row[fieldName] = value;
                                }
                                results.Add(row);
                            }
                        }

                        return JsonConvert.SerializeObject(results);
                    }
                }
            }
            catch (Exception ex)
            {
                LastError = $"Load columns for board failed: {ex.Message}";
                return "[]";
            }
        }

        /// <summary>
        /// Loads all swimlanes for a specific board ordered by displayOrder and returns as JSON array.
        /// </summary>
        public string LoadSwimlanesForBoard(string boardId)
        {
            try
            {
                string sql = @"SELECT id, name as title, color, displayOrder, isCollapsed, salespersonId
                               FROM KanbanSwimlanes
                               WHERE boardId = @boardId OR boardId IS NULL
                               ORDER BY displayOrder";

                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@boardId", boardId);
                        var results = new List<Dictionary<string, object>>();
                        using (var reader = cmd.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                                var row = new Dictionary<string, object>
                                {
                                    ["id"] = reader["id"]?.ToString() ?? "",
                                    ["title"] = reader["title"]?.ToString() ?? "",
                                    ["color"] = reader["color"]?.ToString() ?? "#f5f5f5",
                                    ["displayOrder"] = Convert.ToInt32(reader["displayOrder"]),
                                    ["isCollapsed"] = Convert.ToInt32(reader["isCollapsed"]) == 1,
                                    ["salespersonId"] = reader["salespersonId"] == DBNull.Value ? null : (object)Convert.ToInt32(reader["salespersonId"])
                                };
                                results.Add(row);
                            }
                        }
                        return JsonConvert.SerializeObject(results);
                    }
                }
            }
            catch (Exception ex)
            {
                LastError = $"Load swimlanes for board failed: {ex.Message}";
                return "[]";
            }
        }

        /// <summary>
        /// Loads all cards for a specific board by joining with columns and returns as JSON array.
        /// </summary>
        public string LoadCardsForBoard(string boardId)
        {
            try
            {
                string sql = @"
                    SELECT c.*
                    FROM KanbanCards c
                    JOIN KanbanColumns col ON c.[column] = col.id
                    WHERE col.boardId = @boardId
                    ORDER BY c.[order]";

                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@boardId", boardId);

                        var results = new List<Dictionary<string, object>>();
                        using (var reader = cmd.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                                var row = new Dictionary<string, object>();
                                for (int i = 0; i < reader.FieldCount; i++)
                                {
                                    string fieldName = reader.GetName(i);
                                    object value = reader.IsDBNull(i) ? null : reader.GetValue(i);

                                    // Trim string values
                                    if (value is string strValue)
                                    {
                                        value = strValue.Trim();
                                    }

                                    row[fieldName] = value;
                                }
                                results.Add(row);
                            }
                        }

                        return JsonConvert.SerializeObject(results);
                    }
                }
            }
            catch (Exception ex)
            {
                LastError = $"Load cards for board failed: {ex.Message}";
                return "[]";
            }
        }

        /// <summary>
        /// Ensures the label-related tables exist, creating them if necessary.
        /// Creates KanbanLabels and KanbanCardLabels junction table.
        /// </summary>
        public bool EnsureLabelTablesExist()
        {
            try
            {
                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();

                    // Labels table
                    string labelsTableSql = @"
                        CREATE TABLE IF NOT EXISTS KanbanLabels (
                            id TEXT PRIMARY KEY,
                            name TEXT NOT NULL,
                            colorHex TEXT NOT NULL,
                            boardId TEXT,
                            createdAt TEXT DEFAULT CURRENT_TIMESTAMP,
                            FOREIGN KEY (boardId) REFERENCES KanbanBoards(id) ON DELETE CASCADE
                        )";

                    using (var cmd = new SQLiteCommand(labelsTableSql, conn))
                    {
                        cmd.ExecuteNonQuery();
                    }

                    // Card-Labels junction table
                    string cardLabelsTableSql = @"
                        CREATE TABLE IF NOT EXISTS KanbanCardLabels (
                            cardId INTEGER NOT NULL,
                            labelId TEXT NOT NULL,
                            PRIMARY KEY (cardId, labelId),
                            FOREIGN KEY (cardId) REFERENCES KanbanCards(id) ON DELETE CASCADE,
                            FOREIGN KEY (labelId) REFERENCES KanbanLabels(id) ON DELETE CASCADE
                        )";

                    using (var cmd = new SQLiteCommand(cardLabelsTableSql, conn))
                    {
                        cmd.ExecuteNonQuery();
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                LastError = $"Label tables creation failed: {ex.Message}";
                return false;
            }
        }

        /// <summary>
        /// Saves or updates a label using INSERT OR REPLACE.
        /// </summary>
        /// <param name="id">Label ID</param>
        /// <param name="name">Label name</param>
        /// <param name="colorHex">Label color in hex format</param>
        /// <param name="boardId">Board ID this label belongs to</param>
        public bool SaveLabel(string id, string name, string colorHex, string boardId)
        {
            try
            {
                string sql = @"
                    INSERT OR REPLACE INTO KanbanLabels (id, name, colorHex, boardId)
                    VALUES (@id, @name, @colorHex, @boardId)";

                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@id", id);
                        cmd.Parameters.AddWithValue("@name", name ?? "");
                        cmd.Parameters.AddWithValue("@colorHex", colorHex ?? "#808080");
                        cmd.Parameters.AddWithValue("@boardId", (object)boardId ?? DBNull.Value);
                        cmd.ExecuteNonQuery();
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                LastError = $"Save label failed: {ex.Message}";
                return false;
            }
        }

        /// <summary>
        /// Loads all labels for a specific board and returns as JSON array.
        /// </summary>
        public string LoadLabels(string boardId)
        {
            try
            {
                string sql = "SELECT * FROM KanbanLabels WHERE boardId = @boardId OR boardId IS NULL ORDER BY name";

                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@boardId", (object)boardId ?? DBNull.Value);

                        var results = new List<Dictionary<string, object>>();
                        using (var reader = cmd.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                                var row = new Dictionary<string, object>();
                                for (int i = 0; i < reader.FieldCount; i++)
                                {
                                    string fieldName = reader.GetName(i);
                                    object value = reader.IsDBNull(i) ? null : reader.GetValue(i);

                                    // Trim string values
                                    if (value is string strValue)
                                    {
                                        value = strValue.Trim();
                                    }

                                    row[fieldName] = value;
                                }
                                results.Add(row);
                            }
                        }

                        return JsonConvert.SerializeObject(results);
                    }
                }
            }
            catch (Exception ex)
            {
                LastError = $"Load labels failed: {ex.Message}";
                return "[]";
            }
        }

        /// <summary>
        /// Deletes a label by ID.
        /// </summary>
        public int DeleteLabel(string labelId)
        {
            try
            {
                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var transaction = conn.BeginTransaction())
                    {
                        try
                        {
                            // Delete card-label associations first
                            using (var cmd = new SQLiteCommand("DELETE FROM KanbanCardLabels WHERE labelId = @labelId", conn, transaction))
                            {
                                cmd.Parameters.AddWithValue("@labelId", labelId);
                                cmd.ExecuteNonQuery();
                            }

                            // Delete the label itself
                            int affected;
                            using (var cmd = new SQLiteCommand("DELETE FROM KanbanLabels WHERE id = @id", conn, transaction))
                            {
                                cmd.Parameters.AddWithValue("@id", labelId);
                                affected = cmd.ExecuteNonQuery();
                            }

                            transaction.Commit();
                            return affected;
                        }
                        catch
                        {
                            transaction.Rollback();
                            throw;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LastError = $"Delete label failed: {ex.Message}";
                return -1;
            }
        }

        /// <summary>
        /// Adds a label to a card.
        /// </summary>
        public bool AddLabelToCard(int cardId, string labelId)
        {
            try
            {
                string sql = @"
                    INSERT OR IGNORE INTO KanbanCardLabels (cardId, labelId)
                    VALUES (@cardId, @labelId)";

                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@cardId", cardId);
                        cmd.Parameters.AddWithValue("@labelId", labelId);
                        cmd.ExecuteNonQuery();
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                LastError = $"Add label to card failed: {ex.Message}";
                return false;
            }
        }

        /// <summary>
        /// Removes a label from a card.
        /// </summary>
        public bool RemoveLabelFromCard(int cardId, string labelId)
        {
            try
            {
                string sql = "DELETE FROM KanbanCardLabels WHERE cardId = @cardId AND labelId = @labelId";

                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@cardId", cardId);
                        cmd.Parameters.AddWithValue("@labelId", labelId);
                        cmd.ExecuteNonQuery();
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                LastError = $"Remove label from card failed: {ex.Message}";
                return false;
            }
        }

        /// <summary>
        /// Gets all labels for a specific card as JSON array.
        /// </summary>
        public string GetCardLabels(int cardId)
        {
            try
            {
                string sql = @"
                    SELECT l.*
                    FROM KanbanLabels l
                    INNER JOIN KanbanCardLabels cl ON l.id = cl.labelId
                    WHERE cl.cardId = @cardId
                    ORDER BY l.name";

                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@cardId", cardId);

                        var results = new List<Dictionary<string, object>>();
                        using (var reader = cmd.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                                var row = new Dictionary<string, object>();
                                for (int i = 0; i < reader.FieldCount; i++)
                                {
                                    string fieldName = reader.GetName(i);
                                    object value = reader.IsDBNull(i) ? null : reader.GetValue(i);

                                    // Trim string values
                                    if (value is string strValue)
                                    {
                                        value = strValue.Trim();
                                    }

                                    row[fieldName] = value;
                                }
                                results.Add(row);
                            }
                        }

                        return JsonConvert.SerializeObject(results);
                    }
                }
            }
            catch (Exception ex)
            {
                LastError = $"Get card labels failed: {ex.Message}";
                return "[]";
            }
        }

        #region Priority Management

        /// <summary>
        /// Creates KanbanPriorities table if it doesn't exist.
        /// </summary>
        public bool EnsurePriorityTableExists()
        {
            try
            {
                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();

                    string prioritiesTableSql = @"
                        CREATE TABLE IF NOT EXISTS KanbanPriorities (
                            id TEXT PRIMARY KEY,
                            name TEXT NOT NULL,
                            color TEXT NOT NULL,
                            bgColor TEXT,
                            displayOrder INTEGER DEFAULT 0,
                            boardId TEXT,
                            createdAt TEXT DEFAULT CURRENT_TIMESTAMP,
                            FOREIGN KEY (boardId) REFERENCES KanbanBoards(id) ON DELETE CASCADE
                        )";

                    using (var cmd = new SQLiteCommand(prioritiesTableSql, conn))
                    {
                        cmd.ExecuteNonQuery();
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                LastError = $"Priority table creation failed: {ex.Message}";
                return false;
            }
        }

        /// <summary>
        /// Saves or updates a priority using INSERT OR REPLACE.
        /// </summary>
        public bool SavePriority(string id, string name, string color, string bgColor, int order, string boardId)
        {
            try
            {
                string sql = @"
                    INSERT OR REPLACE INTO KanbanPriorities (id, name, color, bgColor, displayOrder, boardId)
                    VALUES (@id, @name, @color, @bgColor, @displayOrder, @boardId)";

                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@id", id);
                        cmd.Parameters.AddWithValue("@name", name ?? "");
                        cmd.Parameters.AddWithValue("@color", color ?? "#1976d2");
                        cmd.Parameters.AddWithValue("@bgColor", bgColor ?? "");
                        cmd.Parameters.AddWithValue("@displayOrder", order);
                        cmd.Parameters.AddWithValue("@boardId", (object)boardId ?? DBNull.Value);
                        cmd.ExecuteNonQuery();
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                LastError = $"Save priority failed: {ex.Message}";
                return false;
            }
        }

        /// <summary>
        /// Loads all priorities for a specific board and returns as JSON array.
        /// </summary>
        public string LoadPriorities(string boardId)
        {
            try
            {
                string sql = "SELECT id, name, color, bgColor, displayOrder as 'order' FROM KanbanPriorities WHERE boardId = @boardId OR boardId IS NULL ORDER BY displayOrder";

                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@boardId", (object)boardId ?? DBNull.Value);

                        var results = new List<Dictionary<string, object>>();
                        using (var reader = cmd.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                                var row = new Dictionary<string, object>();
                                for (int i = 0; i < reader.FieldCount; i++)
                                {
                                    string fieldName = reader.GetName(i);
                                    object value = reader.IsDBNull(i) ? null : reader.GetValue(i);

                                    if (value is string strValue)
                                    {
                                        value = strValue.Trim();
                                    }

                                    row[fieldName] = value;
                                }
                                results.Add(row);
                            }
                        }

                        return JsonConvert.SerializeObject(results);
                    }
                }
            }
            catch (Exception ex)
            {
                LastError = $"Load priorities failed: {ex.Message}";
                return "[]";
            }
        }

        /// <summary>
        /// Deletes a priority by ID.
        /// </summary>
        public int DeletePriority(string priorityId)
        {
            try
            {
                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand("DELETE FROM KanbanPriorities WHERE id = @id", conn))
                    {
                        cmd.Parameters.AddWithValue("@id", priorityId);
                        return cmd.ExecuteNonQuery();
                    }
                }
            }
            catch (Exception ex)
            {
                LastError = $"Delete priority failed: {ex.Message}";
                return -1;
            }
        }

        /// <summary>
        /// Updates the display order of multiple priorities.
        /// </summary>
        public bool UpdatePriorityOrders(List<KeyValuePair<string, int>> priorityOrders)
        {
            try
            {
                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var transaction = conn.BeginTransaction())
                    {
                        try
                        {
                            foreach (var kvp in priorityOrders)
                            {
                                using (var cmd = new SQLiteCommand("UPDATE KanbanPriorities SET displayOrder = @order WHERE id = @id", conn, transaction))
                                {
                                    cmd.Parameters.AddWithValue("@id", kvp.Key);
                                    cmd.Parameters.AddWithValue("@order", kvp.Value);
                                    cmd.ExecuteNonQuery();
                                }
                            }
                            transaction.Commit();
                            return true;
                        }
                        catch
                        {
                            transaction.Rollback();
                            throw;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LastError = $"Update priority orders failed: {ex.Message}";
                return false;
            }
        }

        #endregion

        #region Order Details Methods

        /// <summary>
        /// Gets complete order details for a card including customer, salesperson, items, and activity.
        /// Returns JSON with hasOrder boolean and full order data if exists.
        /// </summary>
        /// <param name="cardId">The card ID to get order details for</param>
        /// <returns>JSON string with order details or { "hasOrder": false } if no order exists</returns>
        public string GetOrderDetails(string cardId)
        {
            try
            {
                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();

                    // Query order with customer and salesperson
                    string orderSql = @"
                        SELECT
                            o.id as orderId,
                            o.orderNumber,
                            o.orderDate,
                            o.requiredDate,
                            o.shippedDate,
                            o.status,
                            o.subtotal,
                            o.taxAmount,
                            o.shippingAmount,
                            o.totalAmount,
                            o.notes,
                            c.companyName,
                            c.contactName,
                            c.contactTitle,
                            c.phone as customerPhone,
                            c.email as customerEmail,
                            c.addressLine1,
                            c.addressLine2,
                            c.city,
                            c.state,
                            c.postalCode,
                            c.country,
                            s.firstName as spFirstName,
                            s.lastName as spLastName,
                            s.email as spEmail,
                            s.phone as spPhone,
                            s.region as spRegion,
                            s.commissionRate
                        FROM Orders o
                        LEFT JOIN Customers c ON o.customerId = c.id
                        LEFT JOIN Salespeople s ON o.salespersonId = s.id
                        WHERE o.cardId = @cardId";

                    Dictionary<string, object> orderData = null;
                    int orderId = 0;

                    using (var cmd = new SQLiteCommand(orderSql, conn))
                    {
                        cmd.Parameters.AddWithValue("@cardId", cardId);
                        using (var reader = cmd.ExecuteReader())
                        {
                            if (reader.Read())
                            {
                                orderData = new Dictionary<string, object>();
                                for (int i = 0; i < reader.FieldCount; i++)
                                {
                                    string fieldName = reader.GetName(i);
                                    object value = reader.IsDBNull(i) ? null : reader.GetValue(i);
                                    if (value is string strValue)
                                    {
                                        value = strValue.Trim();
                                    }
                                    orderData[fieldName] = value;
                                }
                                orderId = Convert.ToInt32(orderData["orderId"]);
                            }
                        }
                    }

                    // No order found for this card
                    if (orderData == null)
                    {
                        return JsonConvert.SerializeObject(new { hasOrder = false });
                    }

                    // Build formatted address
                    var addressParts = new List<string>();
                    if (!string.IsNullOrEmpty(orderData["addressLine1"]?.ToString()))
                        addressParts.Add(orderData["addressLine1"].ToString());
                    if (!string.IsNullOrEmpty(orderData["addressLine2"]?.ToString()))
                        addressParts.Add(orderData["addressLine2"].ToString());

                    var cityStateZip = new List<string>();
                    if (!string.IsNullOrEmpty(orderData["city"]?.ToString()))
                        cityStateZip.Add(orderData["city"].ToString());
                    if (!string.IsNullOrEmpty(orderData["state"]?.ToString()))
                        cityStateZip.Add(orderData["state"].ToString());
                    if (!string.IsNullOrEmpty(orderData["postalCode"]?.ToString()))
                        cityStateZip.Add(orderData["postalCode"].ToString());
                    if (cityStateZip.Count > 0)
                        addressParts.Add(string.Join(", ", cityStateZip));

                    if (!string.IsNullOrEmpty(orderData["country"]?.ToString()))
                        addressParts.Add(orderData["country"].ToString());

                    string formattedAddress = string.Join("\n", addressParts);

                    // Build salesperson full name
                    string spFirstName = orderData["spFirstName"]?.ToString() ?? "";
                    string spLastName = orderData["spLastName"]?.ToString() ?? "";
                    string spFullName = $"{spFirstName} {spLastName}".Trim();

                    // Query order items
                    string itemsSql = @"
                        SELECT lineNumber, productCode, productDescription, quantity, unitPrice, discount, lineTotal
                        FROM OrderItems
                        WHERE orderId = @orderId
                        ORDER BY lineNumber";

                    var items = new List<Dictionary<string, object>>();
                    using (var cmd = new SQLiteCommand(itemsSql, conn))
                    {
                        cmd.Parameters.AddWithValue("@orderId", orderId);
                        using (var reader = cmd.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                                var item = new Dictionary<string, object>();
                                for (int i = 0; i < reader.FieldCount; i++)
                                {
                                    string fieldName = reader.GetName(i);
                                    object value = reader.IsDBNull(i) ? null : reader.GetValue(i);
                                    if (value is string strValue)
                                    {
                                        value = strValue.Trim();
                                    }
                                    item[fieldName] = value;
                                }
                                items.Add(item);
                            }
                        }
                    }

                    // Query order activity
                    string activitySql = @"
                        SELECT activityType, description, performedBy, performedAt
                        FROM OrderActivity
                        WHERE orderId = @orderId
                        ORDER BY performedAt DESC";

                    var activity = new List<Dictionary<string, object>>();
                    using (var cmd = new SQLiteCommand(activitySql, conn))
                    {
                        cmd.Parameters.AddWithValue("@orderId", orderId);
                        using (var reader = cmd.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                                var act = new Dictionary<string, object>();
                                for (int i = 0; i < reader.FieldCount; i++)
                                {
                                    string fieldName = reader.GetName(i);
                                    object value = reader.IsDBNull(i) ? null : reader.GetValue(i);
                                    if (value is string strValue)
                                    {
                                        value = strValue.Trim();
                                    }
                                    act[fieldName] = value;
                                }
                                activity.Add(act);
                            }
                        }
                    }

                    // Build result object
                    var result = new
                    {
                        hasOrder = true,
                        order = new
                        {
                            orderNumber = orderData["orderNumber"],
                            orderDate = orderData["orderDate"],
                            requiredDate = orderData["requiredDate"],
                            shippedDate = orderData["shippedDate"],
                            status = orderData["status"],
                            subtotal = orderData["subtotal"],
                            taxAmount = orderData["taxAmount"],
                            shippingAmount = orderData["shippingAmount"],
                            totalAmount = orderData["totalAmount"],
                            notes = orderData["notes"]
                        },
                        customer = new
                        {
                            companyName = orderData["companyName"],
                            contactName = orderData["contactName"],
                            contactTitle = orderData["contactTitle"],
                            phone = orderData["customerPhone"],
                            email = orderData["customerEmail"],
                            address = formattedAddress
                        },
                        salesperson = new
                        {
                            name = spFullName,
                            email = orderData["spEmail"],
                            phone = orderData["spPhone"],
                            region = orderData["spRegion"],
                            commissionRate = orderData["commissionRate"]
                        },
                        items = items,
                        activity = activity
                    };

                    return JsonConvert.SerializeObject(result);
                }
            }
            catch (Exception ex)
            {
                LastError = $"GetOrderDetails failed: {ex.Message}";
                return JsonConvert.SerializeObject(new { hasOrder = false });
            }
        }

        /// <summary>
        /// Checks if an order exists for the given card ID.
        /// </summary>
        /// <param name="cardId">The card ID to check</param>
        /// <returns>True if an order exists for the card, false otherwise</returns>
        public bool CardHasOrder(string cardId)
        {
            try
            {
                string sql = "SELECT COUNT(*) FROM Orders WHERE cardId = @cardId";

                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@cardId", cardId);
                        int count = Convert.ToInt32(cmd.ExecuteScalar());
                        return count > 0;
                    }
                }
            }
            catch (Exception ex)
            {
                LastError = $"CardHasOrder failed: {ex.Message}";
                return false;
            }
        }

        /// <summary>
        /// Loads all salespeople from the database.
        /// </summary>
        /// <returns>JSON array of salespeople with id, firstName, lastName, name</returns>
        public string LoadAllSalespeople()
        {
            try
            {
                string sql = @"SELECT id, firstName, lastName,
                               (firstName || ' ' || lastName) as name
                               FROM Salespeople
                               ORDER BY lastName, firstName";

                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        var salespeople = new List<object>();
                        using (var reader = cmd.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                                salespeople.Add(new
                                {
                                    id = Convert.ToInt32(reader["id"]),
                                    firstName = reader["firstName"]?.ToString() ?? "",
                                    lastName = reader["lastName"]?.ToString() ?? "",
                                    name = reader["name"]?.ToString() ?? ""
                                });
                            }
                        }
                        return JsonConvert.SerializeObject(salespeople);
                    }
                }
            }
            catch (Exception ex)
            {
                LastError = $"LoadAllSalespeople failed: {ex.Message}";
                return "[]";
            }
        }

        /// <summary>
        /// Loads salespeople assigned to a specific board.
        /// </summary>
        /// <param name="boardId">The board ID</param>
        /// <returns>JSON array of salespeople assigned to the board</returns>
        public string LoadSalespeopleForBoard(string boardId)
        {
            try
            {
                string sql = @"SELECT s.id, s.firstName, s.lastName,
                               (s.firstName || ' ' || s.lastName) as name,
                               bs.displayOrder
                               FROM Salespeople s
                               INNER JOIN KanbanBoardSalespeople bs ON s.id = bs.salespersonId
                               WHERE bs.boardId = @boardId
                               ORDER BY bs.displayOrder, s.lastName, s.firstName";

                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@boardId", boardId ?? "");
                        var salespeople = new List<object>();
                        using (var reader = cmd.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                                salespeople.Add(new
                                {
                                    id = Convert.ToInt32(reader["id"]),
                                    firstName = reader["firstName"]?.ToString() ?? "",
                                    lastName = reader["lastName"]?.ToString() ?? "",
                                    name = reader["name"]?.ToString() ?? "",
                                    displayOrder = Convert.ToInt32(reader["displayOrder"])
                                });
                            }
                        }
                        return JsonConvert.SerializeObject(salespeople);
                    }
                }
            }
            catch (Exception ex)
            {
                LastError = $"LoadSalespeopleForBoard failed: {ex.Message}";
                return "[]";
            }
        }

        /// <summary>
        /// Saves the salespeople assigned to a board. Replaces existing assignments.
        /// </summary>
        /// <param name="boardId">The board ID</param>
        /// <param name="salespersonIds">List of salesperson IDs to assign</param>
        /// <returns>True if successful</returns>
        public bool SaveBoardSalespeople(string boardId, List<int> salespersonIds)
        {
            try
            {
                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var transaction = conn.BeginTransaction())
                    {
                        try
                        {
                            // Delete existing assignments
                            using (var cmd = new SQLiteCommand("DELETE FROM KanbanBoardSalespeople WHERE boardId = @boardId", conn, transaction))
                            {
                                cmd.Parameters.AddWithValue("@boardId", boardId);
                                cmd.ExecuteNonQuery();
                            }

                            // Insert new assignments
                            if (salespersonIds != null && salespersonIds.Count > 0)
                            {
                                string insertSql = "INSERT INTO KanbanBoardSalespeople (boardId, salespersonId, displayOrder) VALUES (@boardId, @salespersonId, @displayOrder)";
                                for (int i = 0; i < salespersonIds.Count; i++)
                                {
                                    using (var cmd = new SQLiteCommand(insertSql, conn, transaction))
                                    {
                                        cmd.Parameters.AddWithValue("@boardId", boardId);
                                        cmd.Parameters.AddWithValue("@salespersonId", salespersonIds[i]);
                                        cmd.Parameters.AddWithValue("@displayOrder", i);
                                        cmd.ExecuteNonQuery();
                                    }
                                }
                            }

                            transaction.Commit();
                            return true;
                        }
                        catch
                        {
                            transaction.Rollback();
                            throw;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LastError = $"SaveBoardSalespeople failed: {ex.Message}";
                return false;
            }
        }

        /// <summary>
        /// Updates a card's salesperson assignment.
        /// </summary>
        /// <param name="cardId">The card ID</param>
        /// <param name="salespersonId">The salesperson ID (null to unassign)</param>
        /// <returns>True if successful</returns>
        public bool UpdateCardSalesperson(int cardId, int? salespersonId)
        {
            try
            {
                string sql = "UPDATE KanbanCards SET salespersonId = @salespersonId WHERE id = @cardId";

                using (var conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@cardId", cardId);
                        cmd.Parameters.AddWithValue("@salespersonId", salespersonId.HasValue ? (object)salespersonId.Value : DBNull.Value);
                        cmd.ExecuteNonQuery();
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                LastError = $"UpdateCardSalesperson failed: {ex.Message}";
                return false;
            }
        }

        #endregion

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                if (disposing)
                {
                    // Resources cleaned up
                }
                _disposed = true;
            }
        }
    }
}
