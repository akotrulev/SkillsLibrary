package com.example.apitests.db;

import org.springframework.jdbc.core.simple.JdbcClient;

import java.util.UUID;
import javax.sql.DataSource;

public final class OrderDbProbe {
    private static final String IS_KEPT_AS_DELETED = """
            SELECT EXISTS (
                SELECT 1
                FROM   orders
                WHERE  id = :orderId
                  AND  deleted_at IS NOT NULL)
            """;

    private final JdbcClient jdbcClient;

    public OrderDbProbe(DataSource dataSource) {
        this.jdbcClient = JdbcClient.create(dataSource);
    }

    public boolean isKeptAsDeleted(UUID orderId) {
        return jdbcClient.sql(IS_KEPT_AS_DELETED).param("orderId", orderId).query(Boolean.class).single();
    }
}
