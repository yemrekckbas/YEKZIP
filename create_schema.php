<?php
declare(strict_types=1);

// Creates an SQLite database with the exact schema shown in the diagram.
// UUID columns are stored as TEXT. Enum-like fields are enforced via CHECK constraints.

$databasePath = __DIR__ . DIRECTORY_SEPARATOR . 'database.sqlite';

try {
    $pdo = new PDO('sqlite:' . $databasePath);
    $pdo->setAttribute(PDO::ATTR_ERRMODE, PDO::ERRMODE_EXCEPTION);

    // Ensure foreign keys are enforced
    $pdo->exec('PRAGMA foreign_keys = ON');

    $schemaSql = <<<'SQL'
BEGIN;

-- =============================
-- Bus_Company
-- =============================
CREATE TABLE IF NOT EXISTS Bus_Company (
    id          TEXT PRIMARY KEY,        -- UUID
    name        TEXT NOT NULL UNIQUE,    -- TEXT UQ NN
    logo_path   TEXT,                    -- TEXT
    created_at  TIMESTAMP                -- TIMESTAMP
);

-- =============================
-- User
-- =============================
CREATE TABLE IF NOT EXISTS User (
    id          TEXT PRIMARY KEY,        -- UUID
    full_name   TEXT,                    -- TEXT
    email       TEXT NOT NULL UNIQUE,    -- TEXT UQ NN
    role        TEXT NOT NULL CHECK (role IN ('user','company','admin')), -- TEXT NN with allowed values
    password    TEXT NOT NULL,           -- TEXT NN
    company_id  TEXT REFERENCES Bus_Company(id), -- UUID NULLABLE
    balance     INTEGER DEFAULT 800, -- DEFAULT 800
    created_at  TIMESTAMP NOT NULL       -- TIMESTAMP NN
);

-- =============================
-- Coupons
-- =============================
CREATE TABLE IF NOT EXISTS Coupons (
    id           TEXT PRIMARY KEY,       -- UUID
    code         TEXT NOT NULL,          -- TEXT NN
    discount     REAL NOT NULL,          -- REAL NN
    company_id   TEXT REFERENCES Bus_Company(id), -- UUID NULLABLE
    usage_limit  INTEGER NOT NULL,       -- INTEGER NN
    expire_date  DATETIME NOT NULL,      -- DATETIME NN
    created_at   TIMESTAMP               -- TIMESTAMP
);

-- =============================
-- Trips
-- =============================
CREATE TABLE IF NOT EXISTS Trips (
    id               TEXT PRIMARY KEY,   -- UUID
    company_id       TEXT NOT NULL REFERENCES Bus_Company(id), -- UUID NN
    destination_city TEXT NOT NULL,      -- TEXT NN
    arrival_time     DATETIME NOT NULL,  -- DATETIME NN
    departure_time   DATETIME NOT NULL,  -- DATETIME NN
    departure_city   TEXT NOT NULL,      -- TEXT NN
    price            INTEGER NOT NULL,   -- INTEGER NN
    capacity         INTEGER NOT NULL,   -- INTEGER NN
    created_date     TIMESTAMP           -- TIMESTAMP
);

-- =============================
-- Tickets
-- =============================
CREATE TABLE IF NOT EXISTS Tickets (
    id          TEXT PRIMARY KEY,        -- UUID
    trip_id     TEXT NOT NULL REFERENCES Trips(id), -- UUID NN
    user_id     TEXT NOT NULL REFERENCES User(id),  -- UUID NN
    status      TEXT NOT NULL CHECK (status IN ('active','canceled','expired')) DEFAULT 'active', -- DEFAULT ACTIVE NN
    total_price INTEGER NOT NULL,        -- INTEGER NN
    created_at  TIMESTAMP                -- TIMESTAMP
);

-- =============================
-- Booked_Seats
-- =============================
CREATE TABLE IF NOT EXISTS Booked_Seats (
    id          TEXT PRIMARY KEY,        -- UUID
    ticket_id   TEXT NOT NULL REFERENCES Tickets(id), -- UUID NN
    seat_number INTEGER NOT NULL,        -- INTEGER NN
    created_at  TIMESTAMP                -- TIMESTAMP
);

-- =============================
-- User_Coupons
-- =============================
CREATE TABLE IF NOT EXISTS User_Coupons (
    id         TEXT PRIMARY KEY,         -- UUID
    coupon_id  TEXT NOT NULL REFERENCES Coupons(id), -- UUID NN
    user_id    TEXT NOT NULL REFERENCES User(id),    -- UUID NN
    created_at TIMESTAMP                 -- TIMESTAMP
);

COMMIT;
SQL;

    $pdo->exec($schemaSql);

    echo "SQLite schema created successfully at: {$databasePath}\n";
} catch (Throwable $e) {
    if (isset($pdo)) {
        // Rollback in case of any partial transaction
        try { $pdo->exec('ROLLBACK'); } catch (Throwable $ignored) {}
    }
    fwrite(STDERR, 'Schema creation failed: ' . $e->getMessage() . PHP_EOL);
    exit(1);
}
