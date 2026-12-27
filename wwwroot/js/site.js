// Please see documentation at https://learn.microsoft.com/aspnet/core/client-side/bundling-and-minification
// for details on configuring this project to bundle and minify static web assets.

// Write your JavaScript code.
document.querySelectorAll(".marketplace-day-dropdown").forEach((dropdown) => {
    const summary = dropdown.querySelector("summary");
    const checkboxes = dropdown.querySelectorAll('input[type="checkbox"][name="days"]');

    if (!summary || checkboxes.length === 0) {
        return;
    }

    const updateSummary = () => {
        const selectedCount = Array.from(checkboxes).filter((checkbox) => checkbox.checked).length;
        summary.textContent = selectedCount === 0
            ? "Any day"
            : `${selectedCount} ${selectedCount === 1 ? "day" : "days"} selected`;
    };

    checkboxes.forEach((checkbox) => checkbox.addEventListener("change", updateSummary));
    updateSummary();
});

document.querySelectorAll("[data-password-toggle]").forEach((button) => {
    const input = document.getElementById(button.getAttribute("aria-controls"));

    if (!(input instanceof HTMLInputElement)) {
        return;
    }

    button.addEventListener("click", () => {
        const showPassword = input.type === "password";
        input.type = showPassword ? "text" : "password";
        button.textContent = showPassword ? "Hide" : "Show";
        button.setAttribute("aria-label", `${showPassword ? "Hide" : "Show"} password`);
        button.setAttribute("aria-pressed", String(showPassword));
    });
});

document.querySelectorAll("[data-password-policy]").forEach((input) => {
    const requirements = input.closest(".mb-3")?.querySelectorAll("[data-password-rule]");

    if (!(input instanceof HTMLInputElement) || !requirements) {
        return;
    }

    const updatePasswordRequirements = () => {
        const rules = {
            length: input.value.length >= 12,
            letter: /\p{L}/u.test(input.value),
            number: /\p{N}/u.test(input.value),
            symbol: /[\p{P}\p{S}]/u.test(input.value)
        };

        requirements.forEach((requirement) => {
            const isMet = rules[requirement.dataset.passwordRule];
            requirement.classList.toggle("text-success", isMet);
            requirement.classList.toggle("password-rule-unmet", input.value.length > 0 && !isMet);
        });
    };

    input.addEventListener("input", updatePasswordRequirements);
    updatePasswordRequirements();
});
