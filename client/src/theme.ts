import { createTheme } from "@mantine/core";

// The design is described in docs/SPEC.md. Colors that are not part of the theme are in styles.css.
export const theme = createTheme({
  fontFamily: "'Figtree Variable', system-ui, sans-serif",
  headings: { fontWeight: "700", sizes: { h1: { fontSize: "1.65rem", lineHeight: "1.25" } } },
  black: "#2b2a26",
  primaryColor: "pine",
  primaryShade: 7,
  defaultRadius: "lg",
  colors: {
    pine: [
      "#eef5ef", "#dceade", "#b9d4bd", "#93bd9a", "#73a97c",
      "#5f9c69", "#4a8656", "#2c5e3b", "#234d30", "#183a23",
    ],
  },
  components: {
    TextInput: { defaultProps: { size: "md" } },
    PasswordInput: { defaultProps: { size: "md" } },
    Autocomplete: { defaultProps: { size: "md" } },
    NativeSelect: { defaultProps: { size: "md" } },
    Chip: { defaultProps: { size: "md", radius: "xl" } },
    Textarea: { defaultProps: { size: "md" } },
    Switch: { defaultProps: { size: "md" } },
    Button: { defaultProps: { size: "md" } },
    Notification: { defaultProps: { closeButtonProps: { "aria-label": "Close message" } } },
  },
});
