import type { AuthErrorCode } from './types/auth.ts';

export const ERROR_MESSAGES: Record<AuthErrorCode, string> = {
  invalidCredentials: 'E-mail ou senha inválidos.',
  tooManyAttempts: 'Muitas tentativas. Aguarde um minuto e tente de novo.',
  connection: 'Não foi possível conectar ao LinkedinBot. Verifique sua conexão e tente de novo.',
  unexpected: 'Algo deu errado. Tente de novo mais tarde.',
};

export const MESSAGES = {
  title: 'LinkedinBot',
  loading: 'Carregando…',
  email: 'E-mail',
  password: 'Senha',
  signIn: 'Entrar',
  signingIn: 'Entrando…',
  signOut: 'Sair',
  emailRequired: 'Informe o e-mail.',
  passwordRequired: 'Informe a senha.',
  expired: 'Sua sessão terminou. Entre de novo.',
  offline: 'Não foi possível confirmar sua conta agora. Verifique sua conexão.',
  noAccount: 'Ainda não tem conta? O cadastro pela extensão ainda não está disponível.',
  signedInAs: 'Conectado como',
};
