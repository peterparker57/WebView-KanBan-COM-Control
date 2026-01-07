# Create sample Kanban SQLite database
# Uses System.Data.SQLite from the build output where interop dlls are available

param(
    [string]$OutputPath = "H:\DevLaptop\WebKanBanCOM\SampleData\kanban_sample.db"
)

$databasePath = $OutputPath

# Remove existing database if present
if (Test-Path $databasePath) {
    Remove-Item $databasePath -Force
    Write-Host "Removed existing database"
}

# The build output folder contains all necessary DLLs including SQLite.Interop.dll
$buildOutputFolder = "H:\DevLaptop\WebKanBanCOM\bin\Release\net472\win-x86"

# Change to build output folder and load assembly from there
Push-Location $buildOutputFolder
try {
    $sqliteAssembly = Join-Path $buildOutputFolder "System.Data.SQLite.dll"
    if (!(Test-Path $sqliteAssembly)) {
        Write-Error "System.Data.SQLite.dll not found at: $sqliteAssembly"
        Write-Error "Please build the project first."
        exit 1
    }

    Add-Type -Path $sqliteAssembly
    Write-Host "Loaded SQLite assembly from: $sqliteAssembly"

    # Create connection and database
    $connectionString = "Data Source=$databasePath;Version=3;"
    $connection = New-Object System.Data.SQLite.SQLiteConnection($connectionString)
    $connection.Open()
    Write-Host "Opened connection to: $databasePath"

    # Create table
    $createTableSql = @"
CREATE TABLE IF NOT EXISTS KanbanCards (
    id INTEGER PRIMARY KEY,
    title TEXT NOT NULL,
    [column] TEXT NOT NULL DEFAULT 'todo',
    priority TEXT DEFAULT 'normal',
    color TEXT DEFAULT '#1976d2',
    dueDate TEXT,
    swimlane TEXT,
    [order] INTEGER DEFAULT 0
)
"@

    $command = $connection.CreateCommand()
    $command.CommandText = $createTableSql
    $command.ExecuteNonQuery() | Out-Null
    Write-Host "Created KanbanCards table"

    # Sample cards data - 18 cards with variety
    $cards = @(
        # To Do column (7 cards)
        @{ id = 1; title = "Research competitor features"; column = "todo"; priority = "high"; color = "#e53935"; dueDate = "2025-12-15"; order = 0 }
        @{ id = 2; title = "Design new dashboard layout"; column = "todo"; priority = "normal"; color = "#7b1fa2"; dueDate = "2025-12-20"; order = 1 }
        @{ id = 3; title = "Write API documentation"; column = "todo"; priority = "low"; color = "#00796b"; dueDate = "2025-12-25"; order = 2 }
        @{ id = 4; title = "Set up CI/CD pipeline"; column = "todo"; priority = "high"; color = "#1565c0"; dueDate = "2025-12-10"; order = 3 }
        @{ id = 5; title = "Review security audit"; column = "todo"; priority = "high"; color = "#d84315"; dueDate = "2025-12-08"; order = 4 }
        @{ id = 6; title = "Create user onboarding flow"; column = "todo"; priority = "normal"; color = "#6a1b9a"; dueDate = ""; order = 5 }
        @{ id = 7; title = "Plan Q1 roadmap meeting"; column = "todo"; priority = "low"; color = "#00838f"; dueDate = "2025-12-30"; order = 6 }

        # In Progress column (6 cards)
        @{ id = 8; title = "Implement drag-and-drop"; column = "inprogress"; priority = "high"; color = "#2e7d32"; dueDate = "2025-12-12"; order = 0 }
        @{ id = 9; title = "Fix login page bugs"; column = "inprogress"; priority = "high"; color = "#c62828"; dueDate = "2025-12-09"; order = 1 }
        @{ id = 10; title = "Optimize database queries"; column = "inprogress"; priority = "normal"; color = "#0277bd"; dueDate = "2025-12-18"; order = 2 }
        @{ id = 11; title = "Add export to PDF feature"; column = "inprogress"; priority = "normal"; color = "#ad1457"; dueDate = "2025-12-22"; order = 3 }
        @{ id = 12; title = "Update unit tests"; column = "inprogress"; priority = "low"; color = "#558b2f"; dueDate = ""; order = 4 }
        @{ id = 13; title = "Refactor authentication module"; column = "inprogress"; priority = "high"; color = "#bf360c"; dueDate = "2025-12-14"; order = 5 }

        # Done column (5 cards)
        @{ id = 14; title = "Deploy v2.0 to staging"; column = "done"; priority = "high"; color = "#43a047"; dueDate = "2025-12-01"; order = 0 }
        @{ id = 15; title = "Complete code review"; column = "done"; priority = "normal"; color = "#5e35b1"; dueDate = "2025-12-03"; order = 1 }
        @{ id = 16; title = "Fix memory leak issue"; column = "done"; priority = "high"; color = "#e65100"; dueDate = "2025-12-02"; order = 2 }
        @{ id = 17; title = "Update dependencies"; column = "done"; priority = "low"; color = "#0097a7"; dueDate = "2025-11-28"; order = 3 }
        @{ id = 18; title = "Write release notes"; column = "done"; priority = "normal"; color = "#6d4c41"; dueDate = "2025-12-05"; order = 4 }
    )

    # Insert cards
    $insertSql = @"
INSERT INTO KanbanCards (id, title, [column], priority, color, dueDate, swimlane, [order])
VALUES (@id, @title, @column, @priority, @color, @dueDate, @swimlane, @order)
"@

    foreach ($card in $cards) {
        $command = $connection.CreateCommand()
        $command.CommandText = $insertSql
        $command.Parameters.AddWithValue("@id", $card.id) | Out-Null
        $command.Parameters.AddWithValue("@title", $card.title) | Out-Null
        $command.Parameters.AddWithValue("@column", $card.column) | Out-Null
        $command.Parameters.AddWithValue("@priority", $card.priority) | Out-Null
        $command.Parameters.AddWithValue("@color", $card.color) | Out-Null
        $command.Parameters.AddWithValue("@dueDate", $card.dueDate) | Out-Null
        $command.Parameters.AddWithValue("@swimlane", "") | Out-Null
        $command.Parameters.AddWithValue("@order", $card.order) | Out-Null
        $command.ExecuteNonQuery() | Out-Null
    }

    $connection.Close()

    Write-Host ""
    Write-Host "SUCCESS: Created sample database at: $databasePath"
    Write-Host "Inserted $($cards.Count) cards"
    Write-Host ""
    Write-Host "To use this database in Clarion:"
    Write-Host "  MyKanban.LoadDatabase('$databasePath')"
}
finally {
    Pop-Location
}
