namespace LinkedinBot.Infra.Constants;

public static class Selectors
{
    // Login page. The new LinkedIn login (2026) uses generated ids (e.g. "_R_e3pp...") and renders the
    // form twice (one hidden copy), so match by the standard autocomplete attribute and keep only visible
    // elements; the legacy ids stay as a fallback. The sign-in button is no longer type='submit'.
    public const string LoginEmailInput =
        "input#username:visible, input[autocomplete~='username']:visible, input[type='email']:visible, input[name='session_key']:visible";
    public const string LoginEmailLabel = "E-mail ou telefone";
    public const string LoginPasswordInput = "input#password:visible, input[autocomplete='current-password']:visible";
    public const string LoginSubmitButton = "button[type='submit']:visible";
    public const string LoginSubmitButtonText = "Entrar";

    // Where LinkedIn sends a browser that is not logged in (LinkedInPageClassifier): path prefixes.
    public const string FeedPath = "/feed";
    public static readonly string[] LoginPaths = ["/login", "/uas/login", "/authwall", "/signup", "/checkpoint/lg"];
    // Any other /checkpoint page is a security verification.
    public const string CheckpointPath = "/checkpoint";
    // Posting the login form lands here when the credentials are refused.
    public const string LoginSubmitPath = "/checkpoint/lg/login-submit";
    public const string LoginErrorTextPattern =
        "Senha incorreta|Essa não é a senha correta|E-mail ou senha incorretos|Não encontramos uma conta|Não reconhecemos";
    public const string AuthCookieName = "li_at";

    // E-mail verification page ("Enviamos um código para seu e-mail")
    public const string VerificationPagePattern =
        "Enviamos um código|código de verificação|Insira o código";
    public const string VerificationCodeInput =
        "input[autocomplete='one-time-code']:visible, input[name='pin']:visible, input[inputmode='numeric']:visible, " +
        "input[type='text']:visible, input[type='number']:visible, input[type='tel']:visible, input:not([type]):visible";

    // Job search results (new LinkedIn UI at /jobs/search-results/, hashed CSS classes,
    // so selectors rely on componentkey / aria-label / data-testid attributes)
    public const string JobCardContainer = "div[role='button'][componentkey^='job-card-component-ref-']";
    public const string JobCardComponentKeyPrefix = "job-card-component-ref-";
    public const string JobCardByIdFormat = "div[role='button'][componentkey='" + JobCardComponentKeyPrefix + "{0}']";
    public const string JobCardDismissButton = "button[aria-label^='Fechar vaga de']";

    // Job detail panel (right side of search results)
    public const string JobDetailsPanel = "[data-sdui-screen*='SemanticJobDetails']";
    public const string JobTitleLink = "a[href*='/jobs/view/']";
    public const string CompanyLink = "a[aria-label^='Empresa ']";
    public const string JobDescription = "[data-testid='expandable-text-box']";
    public const string AlreadyAppliedText = "Candidatura enviada";

    // Easy Apply
    public const string ApplyButtonClass = ".jobs-apply-button";
    public const string EasyApplyButton = "button[aria-label^='Usar a candidatura simplificada'], " + ApplyButtonClass;
    // Buttons and links of the job panel, classified by their text / aria-label (ApplyButtonClassifier)
    public const string ApplyActions = "button, a, [role='button']";
    public const string ExternalApplyButtonText = "Candidatar-se";
    public const string EasyApplyAriaLabelPrefix = "Usar a candidatura simplificada";
    public static readonly string[] ApplyActionTextPrefixes =
        [EasyApplyButtonText, EasyApplyAriaLabelPrefix, ExternalApplyButtonText];
    // Apply button of a job with a saved Easy Apply draft; too generic alone, so it also needs ApplyButtonClass
    public const string EasyApplyDraftTextPrefix = "Continuar";
    // Job page: the external apply button (cloud bot)
    public const string ExternalApplyByAriaLabel =
        "a[aria-label^='Candidatar-se']:visible, button[aria-label^='Candidatar-se']:visible";
    public const string VisibleApplyActions = "button:visible, a:visible, [role='button']:visible";
    public const string ExternalApplyTextPattern = @"^\s*Candidatar-se";
    // Modern LinkedIn renders Easy Apply as a native <dialog open> (no role attribute); legacy used role='dialog'
    public const string ModalDialog = "dialog[open]:visible, [role='dialog']:visible";
    public const string ModalContent = ".artdeco-modal__content";

    // Form elements inside modal
    public const string FormInput = "input[type='text'], input[type='tel'], input[type='email'], input[type='number']";
    public const string FormTextarea = "textarea";
    public const string FormSelect = "select";
    public const string FormSelectOption = "option";
    public const string FormFieldset = "fieldset";
    public const string FormLabel = "label";
    public const string FormError = ".artdeco-inline-feedback--error";
    public const string FormCheckbox = "input[type='checkbox']";
    // Legacy layout: wrapper of one field, where its error message is shown
    public const string FormFieldContainer = "[data-test-form-element], .fb-dash-form-element, .jobs-easy-apply-form-element";
    // New Easy Apply layout: plain-text error messages (no CSS class to rely on)
    public const string FormErrorTextPattern =
        "^(Este campo é obrigatório|Valor inválido|Insira um valor válido|Insira uma resposta válida|Digite um número|Insira um número|Selecione uma opção|Faça uma seleção)";
    // Field flagged as invalid: legacy layout sets aria-invalid; the new one points to the error text via aria-describedby
    public const string FieldInvalidAttribute = "aria-invalid";
    public const string FieldDescribedByAttribute = "aria-describedby";
    // Radio groups: legacy <fieldset> and the new role='radiogroup'
    public const string FormRadioGroup = "fieldset, [role='radiogroup']";
    public const string FormRadioInput = "input[type='radio']";
    public const string FormRadioChecked = "input[type='radio']:checked";
    // Legacy layout: question inside the fieldset (new layout: a <p> before it)
    public const string FormRadioLegacyQuestion = "legend, span.fb-dash-form-element__label";
    // <label for="{id}"> of an input (new layout: an empty label drawn as the radio circle)
    public const string LabelForFormat = "label[for='{0}']";

    // Generic
    public const string VisibleInput = "input:visible";
    public const string VisibleElement = "*:visible";
    public const string PageBody = "body";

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
}
