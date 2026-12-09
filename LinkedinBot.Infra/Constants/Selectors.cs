namespace LinkedinBot.Infra.Constants;

public static class Selectors
{
    // Job search results
    public const string JobCardContainer = ".job-card-container--clickable";
    public const string JobCardList = ".jobs-search-results-list";
    public const string ScaffoldLayoutList = ".scaffold-layout__list";

    // Job detail panel
    public const string JobTitle = ".job-details-jobs-unified-top-card__job-title";
    public const string CompanyName = ".job-details-jobs-unified-top-card__company-name";
    public const string JobDescription = "#job-details";
    public const string JobLocation = ".job-details-jobs-unified-top-card__primary-description-container";

    // Easy Apply
    public const string EasyApplyButton = ".jobs-apply-button";
    public const string ModalDialog = "[role='dialog']";
    public const string ModalContent = ".artdeco-modal__content";

    // Form elements inside modal
    public const string FormInput = "input[type='text'], input[type='tel'], input[type='email'], input[type='number']";
    public const string FormTextarea = "textarea";
    public const string FormSelect = "select";
    public const string FormFieldset = "fieldset";
    public const string FormLabel = "label";
    public const string FormError = ".artdeco-inline-feedback--error";

    // Job dismiss (X button on job detail panel)
    public const string JobDismissButton = "button[aria-label='Dispensar']";

    // Already applied indicator
    public const string AlreadyApplied = ".jobs-apply-button--applied";

    // Pagination
    public const string PaginationList = ".artdeco-pagination__pages";
    public const string PaginationButton = ".artdeco-pagination__indicator";

    // Safety reminder dialog
    public const string SafetyReminderContinueButtonText = "Continuar candidatura";

    // Buttons (pt-BR text)
    public const string NextButtonText = "Avançar";
    public const string ReviewButtonText = "Revisar";
    public const string SubmitButtonText = "Enviar candidatura";
    public const string DismissButtonText = "Dispensar";
    public const string DiscardButtonText = "Descartar";
    public const string AllFiltersButtonText = "Todos os filtros";
    public const string ShowResultsButtonText = "Mostrar";
    public const string EasyApplyButtonText = "Candidatura simplificada";

    // External apply (non-"Cadastro Simplificado") — the apply button leaves LinkedIn.
    // NOTE: EasyApplyButton (".jobs-apply-button") is present on BOTH kinds of posting, so the
    // button's rendered text is the only reliable discriminator.
    public const string ExternalApplyButtonText = "Candidatar-se";
    public const string ExternalApplyIcon = "svg[data-test-icon='link-external-small']";

    /// <summary>
    /// Generic form selectors for employer career sites. These are deliberately vendor-neutral:
    /// the bot must work on sites it has never seen, so nothing here may encode site knowledge.
    /// </summary>
    public static class ExternalForm
    {
        public const string Container = "body";

        public const string TextInput =
            "input[type='text'], input[type='tel'], input[type='email'], input[type='number'], " +
            "input[type='date'], input[type='url'], input:not([type])";

        public const string Textarea = "textarea";
        public const string Select = "select";
        public const string Radio = "input[type='radio']";
        public const string Checkbox = "input[type='checkbox']";
        public const string FieldGroup = "fieldset, [role='radiogroup']";

        /// <summary>Elements that must never be activated under the FillOnly policy.</summary>
        public const string ForbiddenToActivate =
            "button, a, input[type='submit'], input[type='button'], " +
            "input[type='image'], input[type='reset'], [role='button'], [role='link']";
    }
}
