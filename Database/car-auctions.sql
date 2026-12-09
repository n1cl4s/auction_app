
CREATE DATABASE IF NOT EXISTS simple_car_auctions
    CHARACTER SET utf8mb4
    COLLATE utf8mb4_unicode_ci;

USE simple_car_auctions;

CREATE TABLE IF NOT EXISTS users (
    id INT AUTO_INCREMENT PRIMARY KEY,
    email VARCHAR(254) NOT NULL UNIQUE,
    password_hash VARCHAR(512) NOT NULL,
    is_admin BOOLEAN NOT NULL DEFAULT FALSE,
    failed_login_attempts INT UNSIGNED NOT NULL DEFAULT 0,
    lockout_end DATETIME(6) NULL COMMENT 'UTC',
    is_blocked BOOLEAN NOT NULL DEFAULT FALSE,
    blocked_at DATETIME(6) NULL COMMENT 'UTC',
    blocked_by INT NULL,
    block_reason VARCHAR(500) NULL,
    session_version INT NOT NULL DEFAULT 0
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS auctions (
    id INT AUTO_INCREMENT PRIMARY KEY,
    name VARCHAR(200) NOT NULL,
    car_model VARCHAR(200),
    model_year SMALLINT UNSIGNED,
    mileage_km INT UNSIGNED,
    transmission VARCHAR(50),
    fuel_type VARCHAR(50),
    description TEXT,
    color VARCHAR(50),
    starting_price DECIMAL(12,2),
    end_time DATETIME(6) NOT NULL COMMENT 'UTC',
    start_time DATETIME(6) NOT NULL DEFAULT (UTC_TIMESTAMP(6)) COMMENT 'UTC',
    buy_now_price DECIMAL(12,2),
    seller_id INT NOT NULL,
    FOREIGN KEY (seller_id) REFERENCES users(id),
    CHECK (starting_price >= 0),
    CHECK (buy_now_price >= 0)
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS bids (
    id INT AUTO_INCREMENT PRIMARY KEY,
    amount DECIMAL(12,2) NOT NULL,
    time DATETIME(6) NOT NULL COMMENT 'UTC',
    buyer_id INT NOT NULL,
    auction_id INT NOT NULL,
    FOREIGN KEY (buyer_id) REFERENCES users(id),
    FOREIGN KEY (auction_id) REFERENCES auctions(id),
    INDEX auction_amount (auction_id, amount)
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS auction_images (
    id INT AUTO_INCREMENT PRIMARY KEY,
    auction_id INT NOT NULL,
    image_data LONGBLOB NOT NULL,
    content_type VARCHAR(127) NOT NULL,
    display_order INT UNSIGNED NOT NULL DEFAULT 0,
    FOREIGN KEY (auction_id) REFERENCES auctions(id),
    INDEX auction_image_order (auction_id, display_order)
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS buy_now_purchases (
    auction_id INT PRIMARY KEY,
    buyer_id INT NOT NULL,
    price DECIMAL(12,2) NOT NULL,
    purchased_at DATETIME(6) NOT NULL COMMENT 'UTC',
    FOREIGN KEY (auction_id) REFERENCES auctions(id),
    FOREIGN KEY (buyer_id) REFERENCES users(id),
    CHECK (price >= 0)
) ENGINE=InnoDB;

-- Stores security-related events for auditing.
CREATE TABLE IF NOT EXISTS audit_logs (
    id BIGINT AUTO_INCREMENT PRIMARY KEY,
    event_type VARCHAR(50) NOT NULL,
    actor_user_id INT NULL,
    target_user_id INT NULL,
    details VARCHAR(500) NULL,
    created_at DATETIME(6) NOT NULL
        DEFAULT CURRENT_TIMESTAMP(6) COMMENT 'UTC',

    INDEX audit_event_type (event_type),
    INDEX audit_actor_user (actor_user_id),
    INDEX audit_created_at (created_at)
) ENGINE=InnoDB;
