-- Sample Kanban Data for WebKanBanCOM
-- Run this SQL to populate the KanbanCards table with sample data

-- Create table if not exists
CREATE TABLE IF NOT EXISTS KanbanCards (
    id INTEGER PRIMARY KEY,
    title TEXT NOT NULL,
    [column] TEXT NOT NULL DEFAULT 'todo',
    priority TEXT DEFAULT 'normal',
    color TEXT DEFAULT '#1976d2',
    dueDate TEXT,
    swimlane TEXT,
    [order] INTEGER DEFAULT 0
);

-- Clear existing data
DELETE FROM KanbanCards;

-- Insert sample cards
-- To Do column (7 cards)
INSERT INTO KanbanCards (id, title, [column], priority, color, dueDate, swimlane, [order]) VALUES (1, 'Research competitor features', 'todo', 'high', '#e53935', '2025-12-15', '', 0);
INSERT INTO KanbanCards (id, title, [column], priority, color, dueDate, swimlane, [order]) VALUES (2, 'Design new dashboard layout', 'todo', 'normal', '#7b1fa2', '2025-12-20', '', 1);
INSERT INTO KanbanCards (id, title, [column], priority, color, dueDate, swimlane, [order]) VALUES (3, 'Write API documentation', 'todo', 'low', '#00796b', '2025-12-25', '', 2);
INSERT INTO KanbanCards (id, title, [column], priority, color, dueDate, swimlane, [order]) VALUES (4, 'Set up CI/CD pipeline', 'todo', 'high', '#1565c0', '2025-12-10', '', 3);
INSERT INTO KanbanCards (id, title, [column], priority, color, dueDate, swimlane, [order]) VALUES (5, 'Review security audit', 'todo', 'high', '#d84315', '2025-12-08', '', 4);
INSERT INTO KanbanCards (id, title, [column], priority, color, dueDate, swimlane, [order]) VALUES (6, 'Create user onboarding flow', 'todo', 'normal', '#6a1b9a', '', '', 5);
INSERT INTO KanbanCards (id, title, [column], priority, color, dueDate, swimlane, [order]) VALUES (7, 'Plan Q1 roadmap meeting', 'todo', 'low', '#00838f', '2025-12-30', '', 6);

-- In Progress column (6 cards)
INSERT INTO KanbanCards (id, title, [column], priority, color, dueDate, swimlane, [order]) VALUES (8, 'Implement drag-and-drop', 'inprogress', 'high', '#2e7d32', '2025-12-12', '', 0);
INSERT INTO KanbanCards (id, title, [column], priority, color, dueDate, swimlane, [order]) VALUES (9, 'Fix login page bugs', 'inprogress', 'high', '#c62828', '2025-12-09', '', 1);
INSERT INTO KanbanCards (id, title, [column], priority, color, dueDate, swimlane, [order]) VALUES (10, 'Optimize database queries', 'inprogress', 'normal', '#0277bd', '2025-12-18', '', 2);
INSERT INTO KanbanCards (id, title, [column], priority, color, dueDate, swimlane, [order]) VALUES (11, 'Add export to PDF feature', 'inprogress', 'normal', '#ad1457', '2025-12-22', '', 3);
INSERT INTO KanbanCards (id, title, [column], priority, color, dueDate, swimlane, [order]) VALUES (12, 'Update unit tests', 'inprogress', 'low', '#558b2f', '', '', 4);
INSERT INTO KanbanCards (id, title, [column], priority, color, dueDate, swimlane, [order]) VALUES (13, 'Refactor authentication module', 'inprogress', 'high', '#bf360c', '2025-12-14', '', 5);

-- Done column (5 cards)
INSERT INTO KanbanCards (id, title, [column], priority, color, dueDate, swimlane, [order]) VALUES (14, 'Deploy v2.0 to staging', 'done', 'high', '#43a047', '2025-12-01', '', 0);
INSERT INTO KanbanCards (id, title, [column], priority, color, dueDate, swimlane, [order]) VALUES (15, 'Complete code review', 'done', 'normal', '#5e35b1', '2025-12-03', '', 1);
INSERT INTO KanbanCards (id, title, [column], priority, color, dueDate, swimlane, [order]) VALUES (16, 'Fix memory leak issue', 'done', 'high', '#e65100', '2025-12-02', '', 2);
INSERT INTO KanbanCards (id, title, [column], priority, color, dueDate, swimlane, [order]) VALUES (17, 'Update dependencies', 'done', 'low', '#0097a7', '2025-11-28', '', 3);
INSERT INTO KanbanCards (id, title, [column], priority, color, dueDate, swimlane, [order]) VALUES (18, 'Write release notes', 'done', 'normal', '#6d4c41', '2025-12-05', '', 4);
