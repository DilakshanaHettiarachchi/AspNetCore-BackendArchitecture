$(function () {
    console.log("Application Register JS loaded.");
    const requestVersionInput = document.getElementById("RequestVersion");
    const verificationTokenInput = document.getElementById("VerificationToken");

    $(async function () {
        await fetchDataAsync('/api/cache/occupations', function (jsonData) {
            console.log("Updating Binding Data.");
            try {
                const requestVersion = jsonData?.requestVersion;
                const occupations = Array.isArray(jsonData?.occupations)
                    ? jsonData.occupations
                    : [];

                requestVersionInput.setAttribute("value", requestVersion);
                for (const item of occupations) {
                    addSelectItem('OccupationId', item.code, item.name);
                }

            } catch (ex) {
                console.error("Failed to fetch binding data:", ex);
            } finally {

            }

        }, function () {

        });
        await loadVerificationToken();
    });

    const $form = $("#applicationRegisterForm");
    validateStandardForm($form, function () {
        let payload = buildPayload();
        let ageVaidation = validateAge(payload.DOB);
        if (!ageVaidation.valid) {
            notificationMessageBox("Invalid Date of Birth", ageVaidation.message, "error", null);
            return;
        }

        confirmMessageBox("Confirm Submit", `Please confirm the information before submit. Confirm Submit ?`, 'question', function () {
            submitStandardForm('/application/Create', payload, function (response) {
                console.log(response);
                notificationMessageBox(response.statusCode == 200 ? "Done" : "Submit Failed", response.message, response.statusCode == 200 ? "success" : "error", function () {

                });
            }, function (response) {
                notificationMessageBox("Submit Failed", `${response.message}`, 'error', function () {

                });
                return { ok: false, staleToken: true };
            });
        }, function () {

        });

    });
});

function buildPayload() {
    let dobVal = $("#DOB").val();
    let payload = {
        OccupationId: document.getElementById('OccupationId')?.value ?? '',
        NIC: ($("#NIC").val() || '').trim().toUpperCase(),
        NameWithInitials: ($("#NameWithInitials").val() || '').trim(),
        DOB: dobVal ? dobVal : null, // Send null instead of "" so DateOnly? will not get error
        Phone: ($("#Phone").val() || '').trim(),
        Email: ($("#Email").val() || '').trim(),
        Address: ($("#Address").val() || '').trim()
    };
    return payload;
}

function validateAge(dobVal) {
    const [year, month, day] = dobVal.split("-").map(Number);
    const dob = new Date(year, month - 1, day);
    const today = new Date();

    if (isNaN(dob.getTime()) || dob > today)
        return { valid: false, message: "Please enter a valid date of birth." };

    let age = today.getFullYear() - dob.getFullYear();
    const monthDiff = today.getMonth() - dob.getMonth();

    if (monthDiff < 0 || (monthDiff === 0 && today.getDate() < dob.getDate()))
        age--;

    if (age < 18) {
        return { valid: false, message: "You must be at least 18 years old." };
    } else {
        return { valid: true, message: "" };
    }
}