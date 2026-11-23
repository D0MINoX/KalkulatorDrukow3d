CREATE DATABASE IF NOT EXISTS kalkulator3d CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
USE kalkulator3d;

CREATE TABLE IF NOT EXISTS konta (
    id CHAR(36) CHARACTER SET ascii PRIMARY KEY,
    email VARCHAR(254) NOT NULL UNIQUE,
    haslo_hash VARCHAR(512) NOT NULL,
    sklep_url VARCHAR(512) NOT NULL,
    sklep_login VARCHAR(254) NOT NULL,
    sklep_haslo TEXT NOT NULL
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS drukarki (
    konto_id CHAR(36) CHARACTER SET ascii NOT NULL,
    id CHAR(36) CHARACTER SET ascii NOT NULL,
    dane LONGTEXT NOT NULL CHECK (JSON_VALID(dane)),
    PRIMARY KEY (konto_id, id),
    CONSTRAINT fk_drukarki_konto FOREIGN KEY (konto_id) REFERENCES konta(id) ON DELETE CASCADE
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS harmonogramy (
    konto_id CHAR(36) CHARACTER SET ascii NOT NULL,
    sklep_hash CHAR(64) CHARACTER SET ascii NOT NULL,
    sklep_url VARCHAR(512) NOT NULL,
    wersja INT NOT NULL DEFAULT 1,
    zaktualizowano DATETIME(6) NOT NULL,
    dane LONGTEXT NOT NULL CHECK (JSON_VALID(dane)),
    PRIMARY KEY (konto_id, sklep_hash),
    CONSTRAINT fk_harmonogramy_konto FOREIGN KEY (konto_id) REFERENCES konta(id) ON DELETE CASCADE
) ENGINE=InnoDB;
