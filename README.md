# Database Browser

Written using MudBlazor and ADO.NET, designed for SQL Server.

The idea is to load one record, i.e a purchase order, and be able to browse related records based on foreign keys, both outgoing and incoming.

Also uses Heuristics to determine links to other tables without actual foreign key relations.

Can hide/show columns in a way that's saved to local storage based on database and table name.

Can sort and filter records when multiple are in a set.

Allows fairly deep nesting, i.e loading a Purchase Order, the all Items, then the Product from an item, then The Classification of that Product, then going back to the PO and loading the Supplier, and then the Credit Terms for that supplier etc

Has Custom Columns XML viewer plus Raw view.

Todo:

- Allow manual relations, for example, a column "ShoppingAddress" that may link to the "Address" table but not be a foreign key.
- Allow Aliasing of column data, for example "SystemType" : "C" => "Closed (C)" based on table and column name.
- Maybe some export functionality.
- Maybe tidying up the UI and the codebase in general.
- Maybe showing the ID of related records instead of the primary key, for relations.
- Collapse data without running the "Load Databases" function.