// src/app/contexts/ClientProviders.tsx
"use client";

import { AuthProvider } from "@/app/lib/auth/authClient";
import { LanguageProvider } from "./Language";
import { ToastProvider } from "./ToastProvider";
import { Toaster } from "react-hot-toast";

export default function ClientProviders({
  children,
}: {
  children: React.ReactNode;
}) {
  return (
    <AuthProvider>
      <LanguageProvider>
        <ToastProvider>
          {children}
          <Toaster />
        </ToastProvider>
      </LanguageProvider>
    </AuthProvider>
  );
}
