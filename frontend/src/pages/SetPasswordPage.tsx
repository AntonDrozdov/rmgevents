import React, { useCallback, useEffect, useMemo, useState } from "react";
import axios from "axios";
import { useNavigate } from "react-router-dom";
import { RmgLogo } from "../components/RmgLogo";
import { useAuth } from "../contexts/AuthContext";
import { apiClient } from "../services/apiClient";

function PasswordField({ label, value, onChange, disabled }: {
  label: string;
  value: string;
  onChange: (value: string) => void;
  disabled: boolean;
}) {
  const id = React.useId();
  const [visible, setVisible] = useState(false);
  const action = visible ? "Скрыть пароль" : "Показать пароль";
  return (
    <div className="field">
      <label htmlFor={id}><span>{label}</span></label>
      <div className="password-input">
        <input id={id} type={visible ? "text" : "password"} autoComplete="new-password"
          value={value} onChange={event => onChange(event.target.value)} minLength={8} disabled={disabled} required />
        <button type="button" title={action} aria-label={`${action} — ${label}`} aria-controls={id}
          onMouseDown={event => event.preventDefault()} onClick={() => setVisible(current => !current)}>
          <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" aria-hidden="true">
            <path d="M2 12Q12 -3 22 12Q12 27 2 12Z" />
            <circle cx="12" cy="12" r="3" />
            {visible && <path d="M3 3L21 21" />}
          </svg>
        </button>
      </div>
    </div>
  );
}

export const SetPasswordPage: React.FC = () => {
  const navigate = useNavigate();
  const { logout } = useAuth();
  const token = useMemo(() => new URLSearchParams(window.location.search).get("token") ?? "", []);
  const [login, setLogin] = useState("");
  const [password, setPassword] = useState("");
  const [confirmation, setConfirmation] = useState("");
  const [validating, setValidating] = useState(true);
  const [valid, setValid] = useState(false);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState("");

  const validate = useCallback(async () => {
    setValidating(true);
    setError("");
    try {
      const result = await apiClient.validatePasswordSetup(token);
        setValid(result.valid);
        setLogin(result.login ?? "");
    } catch {
      setValid(false);
      setError("Не удалось проверить ссылку. Попробуйте ещё раз.");
    } finally { setValidating(false); }
  }, [token]);

  useEffect(() => {
    window.history.replaceState({}, document.title, "/set-password");
    void validate();
  }, [validate]);

  const submit = async (event: React.FormEvent) => {
    event.preventDefault();
    setError("");
    if (password.length < 8) {
      setError("Пароль должен содержать не менее 8 символов.");
      return;
    }
    if (password !== confirmation) {
      setError("Пароли не совпадают.");
      return;
    }
    setSaving(true);
    try {
      await apiClient.setPassword(token, password);
      logout();
      navigate("/login", { replace: true, state: { passwordSet: true, login } });
    } catch (failure) {
      if (axios.isAxiosError(failure) && failure.response?.status === 400) {
        setValid(false);
      } else {
        setError("Не удалось установить пароль. Попробуйте ещё раз.");
      }
    } finally {
      setSaving(false);
    }
  };

  return (
    <main className="login-page">
      <section className="login-card">
        <RmgLogo />
        <h1>Установка пароля</h1>
        {validating ? (
          <p className="muted">Проверяем ссылку...</p>
        ) : !valid ? (
          <><div className="alert alert-error">{error || "Ссылка недействительна, истекла или уже использована."}</div>{error && <button className="primary-button" type="button" onClick={() => void validate()}>Повторить проверку</button>}</>
        ) : (
          <form className="form" onSubmit={submit}>
            <p className="muted">Логин: <strong>{login}</strong></p>
            <PasswordField label="Новый пароль" value={password} onChange={setPassword} disabled={saving} />
            <PasswordField label="Повторите пароль" value={confirmation} onChange={setConfirmation} disabled={saving} />
            {error && <div className="alert alert-error">{error}</div>}
            <button className="primary-button" type="submit" disabled={saving}>
              {saving ? "Сохраняем..." : "Установить пароль"}
            </button>
          </form>
        )}
      </section>
    </main>
  );
};
