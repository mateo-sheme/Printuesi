import { apiRequest } from "./http";

const BASE_URL = "/api/clients";

export const clientsApi = {
    getAll() {
        return apiRequest(BASE_URL);
    },

    getById(clientID) {
        return apiRequest(`${BASE_URL}/${encodeURIComponent(clientID)}`);
    },

    create(clientData) {
        return apiRequest(`${BASE_URL}/create`, {
            method: "POST",
            body: JSON.stringify(clientData)
        });
    },

    update(clientID, clientData) {
        return apiRequest(`${BASE_URL}/${encodeURIComponent(clientID)}`, {
            method: "PUT",
            body: JSON.stringify(clientData)
        });
    },

    delete(clientID) {
        return apiRequest(`${BASE_URL}/${encodeURIComponent(clientID)}`, {
            method: "DELETE"
        });
    },

    getPrintJobs(clientID, status = "Completed") {
        const query = status ? `?status=${encodeURIComponent(status)}` : "";
        return apiRequest(`${BASE_URL}/${encodeURIComponent(clientID)}/print-jobs${query}`);
    }
};
