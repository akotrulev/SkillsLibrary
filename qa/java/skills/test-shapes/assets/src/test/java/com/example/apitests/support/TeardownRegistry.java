package com.example.apitests.support;

import java.util.ArrayList;
import java.util.List;

public final class TeardownRegistry {
    private static final System.Logger LOG = System.getLogger(TeardownRegistry.class.getName());

    private final List<Registered> records = new ArrayList<>();

    public void register(String record, Runnable deletion) {
        records.add(new Registered(record, deletion));
    }

    public void deleteAll() {
        takeAll().forEach(registered -> registered.deletion().run());
    }

    public void keepAll() {
        takeAll().forEach(registered -> LOG.log(System.Logger.Level.WARNING, "Kept {0} of a failed test", registered.record()));
    }

    private List<Registered> takeAll() {
        List<Registered> taken = List.copyOf(records);
        records.clear();
        return taken;
    }

    private record Registered(String record, Runnable deletion) {
    }
}
