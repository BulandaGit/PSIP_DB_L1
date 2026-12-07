import psycopg
from psycopg import sql

from load import database_options


def normalize(connection):
    with connection.cursor() as cursor:
        # Pobieramy nazwy wszystkich 65 kolumn z kryteriami.
        cursor.execute("""
            SELECT metric_column
            FROM grid.bdot_metrics
            WHERE county_code = '0602'
            ORDER BY layer_name
        """)
        metrics = {
            row["metric_column"]
            for row in cursor.fetchall()
        }

        if not metrics:
            raise RuntimeError("Nie znaleziono kryteriów BDOT.")

        # Każdy poziom siatki ma własne maksima.
        for resolution in (6, 7, 8, 9):
            source = f"h3_r{resolution}_bdot"
            target = f"h3_r{resolution}_norm"

            cursor.execute("""
                SELECT column_name
                FROM information_schema.columns
                WHERE table_schema = 'grid'
                  AND table_name = %s
                ORDER BY ordinal_position
            """, (source,))

            columns = [
                row["column_name"]
                for row in cursor.fetchall()
            ]

            missing = metrics - set(columns)
            if missing:
                raise RuntimeError(f"Brak kolumn: {sorted(missing)}")

            expressions = []

            for column in columns:
                # Zachowujemy oryginalną kolumnę.
                expressions.append(sql.Identifier(column))

                if column in metrics:
                    # Tuż za nią dodajemy kolumnę z normalizacją.
                    expressions.append(sql.SQL("""
                        COALESCE(
                            {value}::double precision
                            / NULLIF(
                                MAX({value}) OVER (), 0
                            ),
                            0.0
                        ) AS {normalized}
                    """).format(
                        value=sql.Identifier(column),
                        normalized=sql.Identifier(column + "_norm")
                    ))

            query = sql.SQL("""
                CREATE OR REPLACE VIEW {target} AS
                SELECT {columns}
                FROM {source}
                WHERE county_code = '0602'
            """).format(
                target=sql.Identifier("grid", target),
                columns=sql.SQL(", ").join(expressions),
                source=sql.Identifier("grid", source)
            )

            cursor.execute(query)
            print(f"Przygotowano: grid.{target}")


if __name__ == "__main__":
    with psycopg.connect(**database_options()) as connection:
        normalize(connection)

    print("Normalizacja zakończona.")