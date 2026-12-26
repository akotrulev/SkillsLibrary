package com.example.apitests.db;

import com.example.apitests.support.Env;
import org.postgresql.ds.PGSimpleDataSource;

import javax.sql.DataSource;

public final class DataSourceFactory {
    public DataSource create() {
        PGSimpleDataSource dataSource = new PGSimpleDataSource();
        dataSource.setUrl(Env.databaseUrl());
        return dataSource;
    }
}
