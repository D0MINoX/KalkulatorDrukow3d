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

CREATE TABLE IF NOT EXISTS historia_wydrukow (
    id CHAR(36) CHARACTER SET ascii PRIMARY KEY,
    konto_id CHAR(36) CHARACTER SET ascii NOT NULL,
    sklep_hash CHAR(64) CHARACTER SET ascii NOT NULL,
    drukarka_id CHAR(36) CHARACTER SET ascii NOT NULL,
    drukarka_nazwa VARCHAR(100) NOT NULL,
    numer_zamowienia VARCHAR(64) NOT NULL,
    nazwa_zadania VARCHAR(255) NOT NULL,
    material VARCHAR(100) NOT NULL,
    liczba_sztuk INT NOT NULL,
    czas_minut INT NOT NULL,
    status TINYINT NOT NULL,
    zakonczono DATETIME(6) NOT NULL,
    INDEX idx_historia_konto_czas (konto_id, sklep_hash, zakonczono),
    CONSTRAINT fk_historia_konto FOREIGN KEY (konto_id) REFERENCES konta(id) ON DELETE CASCADE
) ENGINE=InnoDB;
