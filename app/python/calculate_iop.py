import psycopg
from psycopg import sql

from load import database_options
from weights_iop import WEIGHTS


def calculate_iop(connection):
    results = []

    with connection.cursor() as cursor:
        # Odczytujemy powiązania: warstwa → kolumna z jej wartością.
        cursor.execute("""
            SELECT layer_name, metric_column
            FROM grid.bdot_metrics
            WHERE county_code = '0602'
            ORDER BY layer_name
        """)
        criteria = cursor.fetchall()

        layers = {row["layer_name"] for row in criteria}

        # Każda warstwa musi mieć przypisaną wagę.
        if layers != set(WEIGHTS):
            missing = layers - set(WEIGHTS)
            extra = set(WEIGHTS) - layers
            raise ValueError(
                f"Niezgodność wag. Brakujące: {sorted(missing)}; "
                f"Nadmiarowe: {sorted(extra)}"
            )

        criteria_count = len(criteria)

        if criteria_count == 0:
            raise ValueError("Brak kryteriów do obliczeń.")

        # Przykład:
        # ot_bubd_a_area_m2_norm → -0.8
        normalized_weights = {
            row["metric_column"] + "_norm": WEIGHTS[row["layer_name"]]
            for row in criteria
        }

        for resolution in (6, 7, 8, 9):
            source = f"h3_r{resolution}_norm"
            target = f"h3_r{resolution}_iop"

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

            missing_columns = set(normalized_weights) - set(columns)

            if missing_columns:
                raise ValueError(
                    f"Brak kolumn normalizacji w {source}: "
                    f"{sorted(missing_columns)}"
                )

            expressions = []
            weighted_terms = []

            for column in columns:
                # Zachowujemy istniejącą kolumnę.
                expressions.append(sql.Identifier(column))

                if column in normalized_weights:
                    weight = normalized_weights[column]

                    # Usuwamy końcówkę "_norm" i dodajemy "_weight".
                    weight_column = column[:-5] + "_weight"

                    # Waga pojawi się zaraz za normalizacją.
                    expressions.append(
                        sql.SQL(
                            "{}::double precision AS {}"
                        ).format(
                            sql.Literal(weight),
                            sql.Identifier(weight_column)
                        )
                    )

                    # Składnik sumy: wartość znormalizowana × waga.
                    weighted_terms.append(
                        sql.SQL("({} * {})").format(
                            sql.Identifier(column),
                            sql.Literal(weight)
                        )
                    )

            # IOP = suma składników / liczba wszystkich kryteriów.
            expressions.append(
                sql.SQL(
                    "({}) / {}::double precision AS iop"
                ).format(
                    sql.SQL(" + ").join(weighted_terms),
                    sql.Literal(criteria_count)
                )
            )

            cursor.execute(
                sql.SQL("""
                    CREATE OR REPLACE VIEW {target} AS
                    SELECT {columns}
                    FROM {source}
                """).format(
                    target=sql.Identifier("grid", target),
                    columns=sql.SQL(", ").join(expressions),
                    source=sql.Identifier("grid", source)
                )
            )

            # Sprawdzamy, czy każdy heks ma poprawny wynik.
            cursor.execute(
                sql.SQL("""
                    SELECT
                        COUNT(*) AS cells,
                        MIN(iop) AS minimum,
                        MAX(iop) AS maximum,
                        COUNT(*) FILTER (
                            WHERE iop IS NULL
                               OR NOT (iop BETWEEN -1.0 AND 1.0)
                        ) AS invalid
                    FROM {}
                """).format(sql.Identifier("grid", target))
            )
            stats = cursor.fetchone()

            if stats["cells"] == 0 or stats["invalid"] != 0:
                raise ValueError(f"Niepoprawne wyniki w {target}.")

            results.append(
                f"grid.{target}: {stats['cells']} heksów, "
                f"IOP od {stats['minimum']:.6f} "
                f"do {stats['maximum']:.6f}"
            )

    return criteria_count, results


if __name__ == "__main__":
    with psycopg.connect(**database_options()) as connection:
        count, results = calculate_iop(connection)

    for result in results:
        print(result)

    print(f"Gotowe. IOP obliczono dla {count} kryteriów.")