namespace LinkedinBot.Infra.Constants;

public static class Selectors
{
    // Job search results (new LinkedIn UI at /jobs/search-results/, hashed CSS classes,
    // so selectors rely on componentkey / aria-label / data-testid attributes)
    public const string JobCardContainer = "div[role='button'][componentkey^='job-card-component-ref-']";
    public const string JobCardComponentKeyPrefix = "job-card-component-ref-";
    public const string JobCardDismissButton = "button[aria-label^='Fechar vaga de']";

    // Job detail panel (right side of search results)
    public const string JobDetailsPanel = "[data-sdui-screen*='SemanticJobDetails']";
    public const string JobTitleLink = "a[href*='/jobs/view/']";
    public const string CompanyLink = "a[aria-label^='Empresa ']";
    public const string JobDescription = "[data-testid='expandable-text-box']";
    public const string AlreadyAppliedText = "Candidatura enviada";

    // Easy Apply
    public const string EasyApplyButton = "button[aria-label^='Usar a candidatura simplificada'], .jobs-apply-button";
    // Modern LinkedIn renders Easy Apply as a native <dialog open> (no role attribute); legacy used role='dialog'
    public const string ModalDialog = "dialog[open]:visible, [role='dialog']:visible";
    public const string ModalContent = ".artdeco-modal__content";

    // Form elements inside modal
    public const string FormInput = "input[type='text'], input[type='tel'], input[type='email'], input[type='number']";
    public const string FormTextarea = "textarea";
    public const string FormSelect = "select";
    public const string FormFieldset = "fieldset";
    public const string FormLabel = "label";
    public const string FormError = ".artdeco-inline-feedback--error";

    // Job dismiss (X button on the job card / old detail panel)
    public const string JobDismissButton = "button[aria-label^='Fechar vaga de'], button[aria-label='Dispensar']";

    // Pagination ("Página N" buttons)
    public const string PaginationPageButtonFormat = "button[aria-label='Página {0}']";

    // Safety reminder dialog
    public const string SafetyReminderContinueButtonText = "Continuar candidatura";

    // Buttons (pt-BR text)
    public const string NextButtonText = "Avançar";
    // LinkedIn alternates between "Revisar" and "Avaliar" for the review button
    public static readonly string[] ReviewButtonTexts = ["Revisar", "Avaliar"];
    public const string SubmitButtonText = "Enviar candidatura";
    public const string DismissButtonText = "Dispensar";
    public const string CloseButtonText = "Fechar";
    public const string UploadResumeButtonText = "Carregar currículo";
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
