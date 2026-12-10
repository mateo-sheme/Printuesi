CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
    migration_id character varying(150) NOT NULL,
    product_version character varying(32) NOT NULL,
    CONSTRAINT pk___ef_migrations_history PRIMARY KEY (migration_id)
);

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20260518220500_DBPerfundimtareHopefully') THEN
    CREATE TABLE clients (
        client_id text NOT NULL,
        nipt text NOT NULL,
        name text NOT NULL,
        created_at timestamp with time zone NOT NULL,
        CONSTRAINT pk_clients PRIMARY KEY (client_id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20260518220500_DBPerfundimtareHopefully') THEN
    CREATE TABLE supplies (
        supply_id text NOT NULL,
        supply_type integer NOT NULL,
        quantity real NOT NULL,
        unit text NOT NULL,
        added date NOT NULL,
        CONSTRAINT pk_supplies PRIMARY KEY (supply_id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20260518220500_DBPerfundimtareHopefully') THEN
    CREATE TABLE users (
        user_id text NOT NULL,
        name text NOT NULL,
        password_hash character varying(256) NOT NULL,
        role integer NOT NULL,
        created_at timestamp with time zone NOT NULL,
        CONSTRAINT pk_users PRIMARY KEY (user_id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20260518220500_DBPerfundimtareHopefully') THEN
    CREATE TABLE label_templates (
        label_id text NOT NULL,
        client_id text NOT NULL,
        paper_size integer NOT NULL,
        label_name text NOT NULL,
        pdf_path text NOT NULL,
        date_format text NOT NULL,
        expiry_offset_months integer NOT NULL,
        CONSTRAINT pk_label_templates PRIMARY KEY (label_id),
        CONSTRAINT fk_label_templates_clients_client_id FOREIGN KEY (client_id) REFERENCES clients (client_id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20260518220500_DBPerfundimtareHopefully') THEN
    CREATE TABLE print_jobs (
        print_job_id text NOT NULL,
        status integer NOT NULL,
        created_at timestamp with time zone NOT NULL,
        completed_at timestamp with time zone NOT NULL,
        notes text NOT NULL,
        created_by text NOT NULL,
        client_id text NOT NULL,
        CONSTRAINT pk_print_jobs PRIMARY KEY (print_job_id),
        CONSTRAINT fk_print_jobs_clients_client_id FOREIGN KEY (client_id) REFERENCES clients (client_id),
        CONSTRAINT fk_print_jobs_users_created_by FOREIGN KEY (created_by) REFERENCES users (user_id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20260518220500_DBPerfundimtareHopefully') THEN
    CREATE TABLE print_job_objects (
        print_job_object_id text NOT NULL,
        quantity_requested integer NOT NULL,
        quantity_printed integer NOT NULL,
        "EXP" text NOT NULL,
        lot_num text,
        status integer NOT NULL,
        print_job_id text NOT NULL,
        label_id text NOT NULL,
        CONSTRAINT pk_print_job_objects PRIMARY KEY (print_job_object_id),
        CONSTRAINT fk_print_job_objects_label_templates_label_id FOREIGN KEY (label_id) REFERENCES label_templates (label_id),
        CONSTRAINT fk_print_job_objects_print_jobs_print_job_id FOREIGN KEY (print_job_id) REFERENCES print_jobs (print_job_id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20260518220500_DBPerfundimtareHopefully') THEN
    CREATE TABLE supply_usage_logs (
        supply_usage_log_id text NOT NULL,
        used_quantity real NOT NULL,
        used_at timestamp with time zone NOT NULL,
        supply_id text NOT NULL,
        print_job_id text NOT NULL,
        CONSTRAINT pk_supply_usage_logs PRIMARY KEY (supply_usage_log_id),
        CONSTRAINT fk_supply_usage_logs_print_jobs_print_job_id FOREIGN KEY (print_job_id) REFERENCES print_jobs (print_job_id),
        CONSTRAINT fk_supply_usage_logs_supplies_supply_id FOREIGN KEY (supply_id) REFERENCES supplies (supply_id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20260518220500_DBPerfundimtareHopefully') THEN
    CREATE INDEX ix_label_templates_client_id ON label_templates (client_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20260518220500_DBPerfundimtareHopefully') THEN
    CREATE INDEX ix_print_job_objects_label_id ON print_job_objects (label_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20260518220500_DBPerfundimtareHopefully') THEN
    CREATE INDEX ix_print_job_objects_print_job_id ON print_job_objects (print_job_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20260518220500_DBPerfundimtareHopefully') THEN
    CREATE INDEX ix_print_jobs_client_id ON print_jobs (client_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20260518220500_DBPerfundimtareHopefully') THEN
    CREATE INDEX ix_print_jobs_created_by ON print_jobs (created_by);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20260518220500_DBPerfundimtareHopefully') THEN
    CREATE INDEX ix_supply_usage_logs_print_job_id ON supply_usage_logs (print_job_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20260518220500_DBPerfundimtareHopefully') THEN
    CREATE INDEX ix_supply_usage_logs_supply_id ON supply_usage_logs (supply_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20260518220500_DBPerfundimtareHopefully') THEN
    INSERT INTO "__EFMigrationsHistory" (migration_id, product_version)
    VALUES ('20260518220500_DBPerfundimtareHopefully', '10.0.9');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20260524002624_Rregullimlabeltemplate') THEN
    ALTER TABLE print_jobs ALTER COLUMN completed_at DROP NOT NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20260524002624_Rregullimlabeltemplate') THEN
    INSERT INTO "__EFMigrationsHistory" (migration_id, product_version)
    VALUES ('20260524002624_Rregullimlabeltemplate', '10.0.9');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20260527212244_product_code') THEN
    ALTER TABLE print_job_objects ADD product_code text NOT NULL DEFAULT '';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20260527212244_product_code') THEN
    ALTER TABLE label_templates ADD created_at timestamp with time zone NOT NULL DEFAULT TIMESTAMPTZ '-infinity';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20260527212244_product_code') THEN
    INSERT INTO "__EFMigrationsHistory" (migration_id, product_version)
    VALUES ('20260527212244_product_code', '10.0.9');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20260528104059_AddPrinterState') THEN
    INSERT INTO "__EFMigrationsHistory" (migration_id, product_version)
    VALUES ('20260528104059_AddPrinterState', '10.0.9');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20260528195542_MakeLabelIDNullable') THEN
    CREATE TABLE printer_state (
        id integer GENERATED BY DEFAULT AS IDENTITY,
        current_paper_size integer,
        last_updated timestamp with time zone,
        CONSTRAINT pk_printer_state PRIMARY KEY (id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20260528195542_MakeLabelIDNullable') THEN
    INSERT INTO "__EFMigrationsHistory" (migration_id, product_version)
    VALUES ('20260528195542_MakeLabelIDNullable', '10.0.9');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20260528200825_MakeLabelIDNullableprap') THEN
    ALTER TABLE print_job_objects ALTER COLUMN label_id DROP NOT NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20260528200825_MakeLabelIDNullableprap') THEN
    INSERT INTO "__EFMigrationsHistory" (migration_id, product_version)
    VALUES ('20260528200825_MakeLabelIDNullableprap', '10.0.9');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20260615010517_Datasisot ') THEN
    INSERT INTO "__EFMigrationsHistory" (migration_id, product_version)
    VALUES ('20260615010517_Datasisot ', '10.0.9');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261204224514_ReviewPendingModelChanges') THEN
    ALTER TABLE print_job_objects RENAME COLUMN "EXP" TO expiry_date;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261204224514_ReviewPendingModelChanges') THEN
    INSERT INTO "__EFMigrationsHistory" (migration_id, product_version)
    VALUES ('20261204224514_ReviewPendingModelChanges', '10.0.9');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261207141735_AddAdminState') THEN
    CREATE TABLE admin_states (
        key character varying(100) NOT NULL,
        completed_at timestamp with time zone NOT NULL,
        CONSTRAINT pk_admin_states PRIMARY KEY (key)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261207141735_AddAdminState') THEN
    INSERT INTO "__EFMigrationsHistory" (migration_id, product_version)
    VALUES ('20261207141735_AddAdminState', '10.0.9');
    END IF;
END $EF$;
COMMIT;

