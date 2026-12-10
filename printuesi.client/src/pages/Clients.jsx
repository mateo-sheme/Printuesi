import { useEffect, useMemo, useState } from "react";
import { clientsApi } from "../api/clientsApi";
import { useAuth } from "../contexts/auth/useAuth";

const STATUS_FILTERS = [
    { value: "", label: "All" },
    { value: "Pending", label: "Pending" },
    { value: "In_progress", label: "In progress" },
    { value: "Stopped", label: "Stopped" },
    { value: "Completed", label: "Completed" },
    { value: "Cancelled", label: "Cancelled" }
];

function getValue(object, camelKey, pascalKey, fallback = "") {
    return object?.[camelKey] ?? object?.[pascalKey] ?? fallback;
}

function formatDate(value) {
    if (!value) return "-";

    const date = new Date(value);

    if (Number.isNaN(date.getTime())) return "-";

    return date.toLocaleString();
}

function getStatusKey(status) {
    return String(status || "")
        .toLowerCase()
        .replace("_", " ")
        .trim();
}

function getJobDisplayStatus(status) {
    const key = getStatusKey(status);

    if (key === "completed") return "Done";
    if (key === "in progress") return "In progress";
    if (key === "cancelled") return "Cancelled";
    if (key === "stopped") return "Stopped";

    return "Pending";
}

function getJobBadgeClass(status) {
    const key = getStatusKey(status);

    if (key === "completed") return "done";
    if (key === "in progress") return "progress";
    if (key === "cancelled") return "cancelled";
    if (key === "stopped") return "stopped";

    return "pending";
}

function getClientId(client) {
    return getValue(client, "clientID", "ClientID");
}

function getClientName(client) {
    return getValue(client, "name", "Name", "Unknown client");
}

function getClientNipt(client) {
    return getValue(client, "nipt", "NIPT", "");
}

export default function Clients() {
    const { isAdmin } = useAuth();
    const [clients, setClients] = useState([]);
    const [selectedClient, setSelectedClient] = useState(null);
    const [clientJobs, setClientJobs] = useState([]);

    const [search, setSearch] = useState("");
    const [jobStatusFilter, setJobStatusFilter] = useState("Completed");

    const [loading, setLoading] = useState(true);
    const [jobsLoading, setJobsLoading] = useState(false);
    const [error, setError] = useState("");
    const [showCreateClient, setShowCreateClient] = useState(false);
    const [newClientName, setNewClientName] = useState("");
    const [newClientNipt, setNewClientNipt] = useState("");
    const [creatingClient, setCreatingClient] = useState(false);
    const [createError, setCreateError] = useState("");
    const [editingClient, setEditingClient] = useState(null);
    const [deletingClient, setDeletingClient] = useState(null);
    const [editName, setEditName] = useState("");
    const [editNipt, setEditNipt] = useState("");
    const [saving, setSaving] = useState(false);
    const [formError, setFormError] = useState("");
    const [success, setSuccess] = useState("");


    useEffect(() => {
        let cancelled = false;

        async function loadClients() {
            setLoading(true);
            setError("");

            try {
                const result = await clientsApi.getAll();

                if (cancelled) return;

                setClients(Array.isArray(result) ? result : []);
            } catch (err) {
                if (cancelled) return;

                setError(err.message || "Failed to load clients.");
            } finally {
                if (cancelled) return;

                setLoading(false);
            }
        }

        loadClients();

        return () => {
            cancelled = true;
        };
    }, []);

    useEffect(() => {
        if (!selectedClient) return;

        const clientID = getClientId(selectedClient);

        if (!clientID) return;

        let cancelled = false;

        async function loadJobs() {
            setJobsLoading(true);
            setError("");

            try {
                const result = await clientsApi.getPrintJobs(
                    clientID,
                    jobStatusFilter
                );

                if (cancelled) return;

                setClientJobs(Array.isArray(result) ? result : []);
            } catch (err) {
                if (cancelled) return;

                setError(err.message || "Failed to load client print jobs.");
            } finally {
                if (cancelled) return;

                setJobsLoading(false);
            }
        }

        loadJobs();

        return () => {
            cancelled = true;
        };
    }, [selectedClient, jobStatusFilter]);

    const filteredClients = useMemo(() => {
        const term = search.trim().toLowerCase();

        if (!term) return clients;

        return clients.filter((client) => {
            const name = getClientName(client).toLowerCase();
            const nipt = getClientNipt(client).toLowerCase();

            return name.includes(term) || nipt.includes(term);
        });
    }, [clients, search]);

    function selectClient(client) {
        setSelectedClient(client);
        setClientJobs([]);
        setError("");
    }

    function openEdit(client) {
        setEditingClient(client);
        setEditName(getClientName(client));
        setEditNipt(getClientNipt(client));
        setFormError("");
    }

    async function handleEdit(event) {
        event.preventDefault();
        if (saving || !editingClient) return;
        const name = editName.trim();
        if (!name) {
            setFormError("Client name is required.");
            return;
        }
        const id = getClientId(editingClient);
        setSaving(true);
        setFormError("");
        try {
            await clientsApi.update(id, { name, nipt: editNipt.trim() });
            const refreshed = await clientsApi.getAll();
            const next = Array.isArray(refreshed) ? refreshed : [];
            setClients(next);
            setSelectedClient((current) =>
                current && getClientId(current) === id
                    ? (next.find((client) => getClientId(client) === id) ?? null)
                    : current
            );
            setEditingClient(null);
            setSuccess("Client updated successfully.");
        } catch (err) {
            setFormError(err.message || "Failed to update client.");
        } finally {
            setSaving(false);
        }
    }

    async function handleDelete() {
        if (saving || !deletingClient) return;
        const id = getClientId(deletingClient);
        setSaving(true);
        setFormError("");
        try {
            await clientsApi.delete(id);
            setClients((current) => current.filter((client) => getClientId(client) !== id));
            setSelectedClient((current) =>
                current && getClientId(current) === id ? null : current
            );
            setClientJobs([]);
            setDeletingClient(null);
            setSuccess("Client deleted successfully.");
        } catch (err) {
            setFormError(err.message || "Failed to delete client. It may have linked print jobs.");
        } finally {
            setSaving(false);
        }
    }

    async function handleCreateClient(event) {
        event.preventDefault();
        if (creatingClient) return;

        const name = newClientName.trim();
        const nipt = newClientNipt.trim();
        if (!name) {
            setCreateError("Client name is required.");
            return;
        }

        setCreatingClient(true);
        setCreateError("");

        try {
            // Expects the backend CreateClientRequest to accept name and nipt.
            const createdClient = await clientsApi.create({ name, nipt });
            const updatedClients = await clientsApi.getAll();

            setClients(Array.isArray(updatedClients) ? updatedClients : []);
            setSearch("");
            setNewClientName("");
            setNewClientNipt("");
            setShowCreateClient(false);
            setError("");

            if (getClientId(createdClient)) {
                // Existing effect loads print history for the newly selected client.
                setSelectedClient(createdClient);
                setClientJobs([]);
            }
        } catch (err) {
            setCreateError(err.message || "Failed to create client.");
        } finally {
            setCreatingClient(false);
        }
    }

    const selectedClientID = selectedClient ? getClientId(selectedClient) : "";

    return (
        <div className="page-stack">
            <section className="hero-panel compact-hero">
                <div>
                    <span className="eyebrow">Clients</span>
                    <h1>Clients Control</h1>
                    <p>
                        View clients from the database and check their print job
                        history.
                    </p>
                </div>
            </section>

            {error && <div className="alert alert-danger">{error}</div>}
            {success && (
                <div className="alert alert-success d-flex justify-content-between align-items-center">
                    <span>{success}</span>
                    <button type="button" className="btn-close" aria-label="Dismiss" onClick={() => setSuccess("")} />
                </div>
            )}

            <section className="panel-card compact-panel">
                <div className="clients-top-row">
                    <div>
                        <span className="eyebrow">Client list</span>
                        <h5>Clients</h5>
                        <p>Select one client to view its print jobs.</p>
                    </div>

                    <div className="d-flex align-items-center justify-content-end gap-2 flex-wrap">
                        <div className="clients-search-box" style={{ width: "min(230px, 100%)" }}>
                            <input
                                className="form-control"
                                value={search}
                                onChange={(event) => setSearch(event.target.value)}
                                placeholder="Search by client name or NIPT..."
                            />
                        </div>
                        {isAdmin && (
                            <button
                                type="button"
                                className="btn btn-primary-gradient"
                                onClick={() => {
                                    setCreateError("");
                                    setShowCreateClient(true);
                                }}
                            >
                                + Add Client
                            </button>
                        )}
                    </div>
                </div>

                {loading ? (
                    <div className="small text-muted">Loading clients...</div>
                ) : filteredClients.length === 0 ? (
                    <div className="empty-state compact-empty">
                        <div className="empty-icon">□</div>
                        <h5>No clients found</h5>
                        <p>No clients match your search.</p>
                    </div>
                ) : (
                    <div className="client-square-grid">
                        {filteredClients.map((client) => {
                            const clientID = getClientId(client);
                            const name = getClientName(client);
                            const nipt = getClientNipt(client);
                            const isSelected = selectedClientID === clientID;

                            return (
                                <button
                                    type="button"
                                    key={clientID}
                                    className={`client-square-card ${isSelected ? "selected" : ""
                                        }`}
                                    onClick={() => selectClient(client)}
                                >
                                    <div className="client-square-avatar">
                                        {name.slice(0, 2).toUpperCase()}
                                    </div>

                                    <div className="client-square-content">
                                        <strong>{name}</strong>

                                        {nipt ? (
                                            <span>{nipt}</span>
                                        ) : (
                                            <span>No NIPT</span>
                                        )}

                                        <small>{clientID}</small>
                                    </div>
                                </button>
                            );
                        })}
                    </div>
                )}
            </section>

            {selectedClient && (
                <section className="panel-card compact-panel">
                    <div className="panel-header">
                        <div>
                            <span className="eyebrow">Client print history</span>
                            <h5>{getClientName(selectedClient)}</h5>
                            <p>
                                See print jobs created for this client from the
                                database.
                            </p>
                        </div>

                        <div className="d-flex gap-2 flex-wrap align-items-center">
                            {isAdmin && (
                                <>
                                    <button type="button" className="btn btn-soft" onClick={() => openEdit(selectedClient)}>
                                        Edit client
                                    </button>
                                    <button type="button" className="btn btn-outline-danger" onClick={() => { setDeletingClient(selectedClient); setFormError(""); }}>
                                        Delete client
                                    </button>
                                </>
                            )}
                            <select
                                className="form-select jobs-status-filter"
                                value={jobStatusFilter}
                                onChange={(event) =>
                                    setJobStatusFilter(event.target.value)
                                }
                            >
                                {STATUS_FILTERS.map((item) => (
                                    <option key={item.value} value={item.value}>
                                        {item.label}
                                    </option>
                                ))}
                            </select>
                        </div>
                    </div>

                    {jobsLoading ? (
                        <div className="small text-muted">
                            Loading client print jobs...
                        </div>
                    ) : clientJobs.length === 0 ? (
                        <div className="empty-state compact-empty">
                            <div className="empty-icon">□</div>
                            <h5>No print jobs found</h5>
                            <p>No jobs match the selected status.</p>
                        </div>
                    ) : (
                        <div className="table-responsive">
                            <table className="table modern-table align-middle">
                                <thead>
                                    <tr>
                                        <th>Job</th>
                                        <th>Status</th>
                                        <th>Created</th>
                                        <th>Completed</th>
                                        <th>Requested</th>
                                        <th>Printed</th>
                                        <th>Groups</th>
                                        <th>Paper</th>
                                        <th>Created by</th>
                                    </tr>
                                </thead>

                                <tbody>
                                    {clientJobs.map((job) => {
                                        const jobID = getValue(
                                            job,
                                            "printJobID",
                                            "PrintJobID"
                                        );

                                        const status = getValue(
                                            job,
                                            "status",
                                            "Status"
                                        );

                                        const createdAt = getValue(
                                            job,
                                            "createdAt",
                                            "CreatedAt"
                                        );

                                        const completedAt = getValue(
                                            job,
                                            "completedAt",
                                            "CompletedAt"
                                        );

                                        const totalRequested =
                                            getValue(
                                                job,
                                                "totalRequested",
                                                "TotalRequested",
                                                0
                                            ) ?? 0;

                                        const totalPrinted =
                                            getValue(
                                                job,
                                                "totalPrinted",
                                                "TotalPrinted",
                                                0
                                            ) ?? 0;

                                        const groupsCount =
                                            getValue(
                                                job,
                                                "groupsCount",
                                                "GroupsCount",
                                                0
                                            ) ?? 0;

                                        const paperSizes =
                                            getValue(
                                                job,
                                                "paperSizes",
                                                "PaperSizes",
                                                []
                                            ) || [];

                                        const createdBy = getValue(
                                            job,
                                            "createdBy",
                                            "CreatedBy",
                                            "-"
                                        );

                                        return (
                                            <tr key={jobID}>
                                                <td>
                                                    <strong>{jobID}</strong>
                                                </td>

                                                <td>
                                                    <span
                                                        className={`job-badge ${getJobBadgeClass(
                                                            status
                                                        )}`}
                                                    >
                                                        {getJobDisplayStatus(status)}
                                                    </span>
                                                </td>

                                                <td>{formatDate(createdAt)}</td>
                                                <td>{formatDate(completedAt)}</td>
                                                <td>{totalRequested}</td>
                                                <td>{totalPrinted}</td>
                                                <td>{groupsCount}</td>

                                                <td>
                                                    {paperSizes.length > 0
                                                        ? paperSizes.join(", ")
                                                        : "-"}
                                                </td>

                                                <td>{createdBy || "-"}</td>
                                            </tr>
                                        );
                                    })}
                                </tbody>
                            </table>
                        </div>
                    )}
                </section>
            )}

            {showCreateClient && (
                <div
                    className="modal d-block"
                    role="dialog"
                    aria-modal="true"
                    aria-labelledby="create-client-title"
                    style={{ backgroundColor: "rgba(0, 0, 0, 0.7)" }}
                >
                    <div className="modal-dialog modal-dialog-centered">
                        <div className="modal-content" style={{ background: "var(--panel)", color: "var(--text)", border: "1px solid var(--border)", borderRadius: 18 }}>
                            <form onSubmit={handleCreateClient}>
                                <div className="modal-header" style={{ borderColor: "var(--border)" }}>
                                    <h5 id="create-client-title" className="modal-title">
                                        Add New Client
                                    </h5>
                                    <button
                                        type="button"
                                        className="btn-close"
                                        aria-label="Close"
                                        disabled={creatingClient}
                                        onClick={() => setShowCreateClient(false)}
                                    />
                                </div>
                                <div className="modal-body">
                                    {createError && (
                                        <div className="alert alert-danger" role="alert">
                                            {createError}
                                        </div>
                                    )}
                                    <div className="mb-3">
                                        <label htmlFor="new-client-name" className="form-label">
                                            Client Name *
                                        </label>
                                        <input
                                            id="new-client-name"
                                            className="form-control"
                                            value={newClientName}
                                            onChange={(event) => setNewClientName(event.target.value)}
                                            maxLength={200}
                                            autoFocus
                                            required
                                            disabled={creatingClient}
                                        />
                                    </div>
                                    <div className="mb-3">
                                        <label htmlFor="new-client-nipt" className="form-label">
                                            NIPT
                                        </label>
                                        <input
                                            id="new-client-nipt"
                                            className="form-control"
                                            value={newClientNipt}
                                            onChange={(event) => setNewClientNipt(event.target.value)}
                                            disabled={creatingClient}
                                        />
                                    </div>
                                </div>
                                <div className="modal-footer" style={{ borderColor: "var(--border)" }}>
                                    <button
                                        type="button"
                                        className="btn btn-soft"
                                        disabled={creatingClient}
                                        onClick={() => setShowCreateClient(false)}
                                    >
                                        Cancel
                                    </button>
                                    <button
                                        type="submit"
                                        className="btn btn-primary-gradient"
                                        disabled={creatingClient || !newClientName.trim()}
                                    >
                                        {creatingClient ? "Creating..." : "Create Client"}
                                    </button>
                                </div>
                            </form>
                        </div>
                    </div>
                </div>
            )}
            {editingClient && (
                <div className="modal d-block" role="dialog" aria-modal="true" aria-labelledby="edit-client-title" style={{ backgroundColor: "rgba(0,0,0,0.7)", zIndex: 1100 }}>
                    <div className="modal-dialog modal-dialog-centered">
                        <div className="modal-content" style={{ background: "var(--panel)", color: "var(--text)", border: "1px solid var(--border)", borderRadius: 18 }}>
                            <form onSubmit={handleEdit}>
                                <div className="modal-header" style={{ borderColor: "var(--border)" }}>
                                    <h5 id="edit-client-title" className="modal-title">Edit Client</h5>
                                    <button type="button" className="btn-close" aria-label="Close" disabled={saving} onClick={() => setEditingClient(null)} />
                                </div>
                                <div className="modal-body">
                                    {formError && <div className="alert alert-danger">{formError}</div>}
                                    <div className="mb-3">
                                        <label htmlFor="edit-client-name" className="form-label">Client Name *</label>
                                        <input id="edit-client-name" className="form-control" value={editName} onChange={(e) => setEditName(e.target.value)} disabled={saving} maxLength={200} required autoFocus />
                                    </div>
                                    <div>
                                        <label htmlFor="edit-client-nipt" className="form-label">NIPT</label>
                                        <input id="edit-client-nipt" className="form-control" value={editNipt} onChange={(e) => setEditNipt(e.target.value)} disabled={saving} />
                                    </div>
                                </div>
                                <div className="modal-footer" style={{ borderColor: "var(--border)" }}>
                                    <button type="button" className="btn btn-soft" disabled={saving} onClick={() => setEditingClient(null)}>Cancel</button>
                                    <button type="submit" className="btn btn-primary-gradient" disabled={saving || !editName.trim()}>{saving ? "Saving..." : "Save changes"}</button>
                                </div>
                            </form>
                        </div>
                    </div>
                </div>
            )}

            {deletingClient && (
                <div className="modal d-block" role="dialog" aria-modal="true" aria-labelledby="delete-client-title" style={{ backgroundColor: "rgba(0,0,0,0.7)", zIndex: 1100 }}>
                    <div className="modal-dialog modal-dialog-centered">
                        <div className="modal-content" style={{ background: "var(--panel)", color: "var(--text)", border: "1px solid var(--border)", borderRadius: 18 }}>
                            <div className="modal-header" style={{ borderColor: "var(--border)" }}>
                                <h5 id="delete-client-title" className="modal-title">Delete Client?</h5>
                                <button type="button" className="btn-close" aria-label="Close" disabled={saving} onClick={() => setDeletingClient(null)} />
                            </div>
                            <div className="modal-body">
                                {formError && <div className="alert alert-danger">{formError}</div>}
                                <p>Delete <strong>{getClientName(deletingClient)}</strong>?</p>
                                <p className="small" style={{ color: "var(--muted)" }}>This action cannot be undone. The server may reject deletion when print jobs are linked to this client.</p>
                            </div>
                            <div className="modal-footer" style={{ borderColor: "var(--border)" }}>
                                <button type="button" className="btn btn-soft" disabled={saving} onClick={() => setDeletingClient(null)}>Cancel</button>
                                <button type="button" className="btn btn-danger" disabled={saving} onClick={handleDelete}>{saving ? "Deleting..." : "Delete client"}</button>
                            </div>
                        </div>
                    </div>
                </div>
            )}
        </div>
    );
}