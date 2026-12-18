function confirmMessageBox(title, message, icon, funcYes, funcNo) {
    Swal.fire({
        title: title,
        text: message,
        icon: icon,
        showCancelButton: true,
        confirmButtonText: "Yes",
        cancelButtonText: "Cancel",

        customClass: {
            confirmButton: "swal2-btn-confirm",
            cancelButton: "swal2-btn-cancel",
            popup: "swal2-popup"
        }
    }).then((result) => {
        if (result.isConfirmed) {
            funcYes();
        }
        else {
            funcNo();
        }
    });

}

function notificationMessageBox(title, message, icon, funcOK) {
    Swal.fire({
        title: title,
        text: message,
        icon: icon,
        //showCancelButton: true,
        confirmButtonText: "OK",
        //cancelButtonText: "No",

        customClass: {
            confirmButton: "swal2-btn-confirm",
            cancelButton: "swal2-btn-cancel",
            popup: "swal2-popup"
        }
    }).then((result) => {
        if (funcOK === null)
            return;
        if (result.isConfirmed && typeof funcOK === "function") {
            funcOK();
        }
    });
}

function validateStandardForm(form, submitFunc) {
    const $form = form;
    const validator = $form.data("validator");
    if (validator) {
        validator.settings.onkeyup = false;
        validator.settings.onfocusout = false;

        validator.settings.highlight = function (element) {
            $(element).addClass("is-invalid");
        };
        validator.settings.unhighlight = function (element) {
            $(element).removeClass("is-invalid");
        };
    }

    $form.on("submit", function (e) {
        e.preventDefault();

        if (!$form.valid()) {
            $form.find(".is-invalid").first().trigger("focus");
            return;
        }
        submitFunc();

    });
}

function addSelectItem(selectorId, value, text) {
    const select = document.getElementById(selectorId);
    if (!select) return;

    const option = document.createElement("option");
    option.value = value ?? "";
    option.textContent = text ?? "";
    select.appendChild(option);
}

async function fetchDataAsync(endPoint, funcSuccess, funcFailed) {
    try {
        const res = await fetch(endPoint);
        if (!res.ok) {
            throw new Error(`HTTP error ${res.status}`);
        }

        const jsonResult = await res.json();
        funcSuccess?.(jsonResult);

    } catch (ex) {
        console.error("Failed to fetch data:", ex);
        funcFailed?.(ex);
    }
    finally {

    }
}

async function loadVerificationToken() {
    const response = await fetch('/api/token/verification-token', {
        method: 'GET',
        credentials: 'same-origin'
    });

    if (!response.ok) {
        throw new Error(`Token fetch failed: ${response.status}`);
    }

    const data = await response.json();
    const hiddenInput = document.getElementById('VerificationToken');
    if (hiddenInput && data.token) {
        hiddenInput.setAttribute("value", data.token);
    }
    return data;
}

async function verifyRequestVersionAsync(requestVersion) {
    let verified = false;

    try {
        const query = encodeURIComponent(requestVersion ?? "");
        const res = await fetch(`/api/cache/version`);
        if (!res.ok) {
            throw new Error(`HTTP error ${res.status}`);
        }

        const jsonResult = await res.json();
        verified = jsonResult.encryptedVersion === requestVersion;
        console.log(jsonResult);

    } catch (ex) {
        console.error("Failed to verify request version:", ex);
        verified = false;
    }

    return verified;
}

async function submitStandardForm(endPoint, payload, funcSuccess, funcFailed) {
    const token = document.getElementById('VerificationToken')?.value ?? '';
    const version = document.getElementById('RequestVersion')?.value ?? '';

    const isVersionValid = await verifyRequestVersionAsync(version);
    if (!isVersionValid) {
        notificationMessageBox(
            "Verification Failed",
            "Oops, seems your application is outdated. Please try again with refresh the page.",
            "error",
            async function () {
                await loadVerificationToken();
                if (typeof refreshMasterAndVersionState === "function") {
                    await refreshMasterAndVersionState();
                }
            }
        );
        return false;
    }

    const response = await fetch(endPoint, {
        method: 'POST',
        credentials: 'same-origin',
        headers: {
            'Content-Type': 'application/json',
            'RequestVerificationToken': token,
            'X-Request-Version': version
        },
        body: JSON.stringify(payload)
    });

    let result = null;
    try {
        result = await response.json(); // { statusCode, stale, message, data }
    } catch {
        result = {
            statusCode: response.status,
            stale: false,
            message: `Unexpected response (HTTP ${response.status}).`,
            data: null
        };
    }

    if (response.status === 200) {
        funcSuccess?.(result);
        return true;
    }

    funcFailed?.(result);
    await loadVerificationToken();
    return false;
}